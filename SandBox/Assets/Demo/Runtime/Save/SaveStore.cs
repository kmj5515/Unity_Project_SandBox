using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 저장 슬롯 파일. 자동 저장 1칸 + 수동 3칸, 폴더 하나에 슬롯마다 JSON 한 개.
    /// 쓰기는 임시 파일에 쓴 뒤 교체해서, 쓰는 도중 꺼져도 기존 저장이 깨지지 않는다.
    /// 읽기·쓰기 실패는 예외 대신 경고 + false. 모르는 슬롯 이름은 프로그래밍 오류라 예외.
    /// </summary>
    public sealed class SaveStore
    {
        public const string AutoSlot = "auto";
        public static readonly IReadOnlyList<string> ManualSlots = new[] { "slot1", "slot2", "slot3" };
        public static readonly IReadOnlyList<string> AllSlots = new[] { AutoSlot }.Concat(ManualSlots).ToArray();

        private const string Extension = ".json";
        private const string TempSuffix = ".tmp";

        public SaveStore(string directory)
        {
            if (string.IsNullOrEmpty(directory)) throw new ArgumentException("저장 폴더가 비었습니다.", nameof(directory));
            Directory = directory;
        }

        public static SaveStore Default => new(Path.Combine(Application.persistentDataPath, "saves"));

        public string Directory { get; }

        public string PathOf(string slot)
        {
            if (!AllSlots.Contains(slot)) throw new ArgumentException($"모르는 슬롯 '{slot}'", nameof(slot));
            return Path.Combine(Directory, slot + Extension);
        }

        public bool Exists(string slot) => File.Exists(PathOf(slot));

        /// <summary>없으면 false(경고 없음). 깨졌거나 읽을 수 없으면 경고 후 false.</summary>
        public bool TryLoad(string slot, out SaveData data)
        {
            data = null;
            string path = PathOf(slot);
            if (!File.Exists(path)) return false;
            try
            {
                if (SaveData.TryParse(File.ReadAllText(path, Encoding.UTF8), out data, out string error)) return true;
                Debug.LogWarning($"[Save] '{SaveFormat.SlotName(slot)}' 저장을 읽을 수 없습니다({error}): {path}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Save] '{SaveFormat.SlotName(slot)}' 저장을 읽지 못했습니다: {e.Message}");
            }
            return false;
        }

        public bool TrySave(string slot, SaveData data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            string path = PathOf(slot);
            string temp = path + TempSuffix;
            try
            {
                System.IO.Directory.CreateDirectory(Directory);
                File.WriteAllText(temp, data.ToJson(), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Save] '{SaveFormat.SlotName(slot)}'에 저장하지 못했습니다: {e.Message}");
                TryDelete(temp);
                return false;
            }
        }

        public bool Delete(string slot)
        {
            string path = PathOf(slot);
            if (!File.Exists(path)) return false;
            return TryDelete(path);
        }

        /// <summary>읽을 수 있는 저장 중 가장 최근 것. 없으면 null.</summary>
        public string LatestSlot()
        {
            string latest = null;
            var latestAt = DateTime.MinValue;
            foreach (string slot in AllSlots)
            {
                if (!TryLoad(slot, out var data)) continue;
                if (latest != null && data.SavedAt <= latestAt) continue;
                latest = slot;
                latestAt = data.SavedAt;
            }
            return latest;
        }

        private static bool TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Save] 파일을 지우지 못했습니다: {e.Message}");
                return false;
            }
        }
    }
}
