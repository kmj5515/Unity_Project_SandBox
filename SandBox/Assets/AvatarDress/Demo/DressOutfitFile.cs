using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AvatarDress.Demo
{
    /// <summary>
    /// "내 코디" 저장 칸을 파일 하나(JSON)에 둔다. 꾸미기 데모와 마을 데모가 같은 파일을 쓴다.
    /// 저장은 DressPresetFile 과 같이 임시 파일에 다 쓴 뒤 교체한다. 입출력 오류는 경고 후 false.
    /// </summary>
    public sealed class DressOutfitFile : IDressOutfitStore, IDressOutfitPhotoStore
    {
        public const int DefaultCapacity = 6;
        private const string TempSuffix = ".tmp";

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "avatar_outfits.json");

        [Serializable]
        private sealed class Data
        {
            public int version = 1;
            public List<Entry> slots = new();
        }

        [Serializable]
        private sealed class Entry
        {
            public bool used;
            public string name;
            public DressPreset preset = new();
        }

        private readonly string path;
        private Data data;

        public DressOutfitFile(string path, int capacity = DefaultCapacity)
        {
            this.path = path;
            Capacity = Mathf.Max(1, capacity);
        }

        public int Capacity { get; }

        public bool TryGet(int index, out string name, out DressPreset preset)
        {
            name = null;
            preset = null;
            var entry = EntryAt(index);
            if (entry == null || !entry.used || entry.preset == null) return false;
            name = entry.name;
            preset = entry.preset;
            return true;
        }

        public bool Set(int index, string name, DressPreset preset)
        {
            if (preset == null || index < 0 || index >= Capacity) return false;
            var copy = Clone(preset);
            if (copy == null) return false;
            return Write(index, new Entry { used = true, name = name, preset = copy });
        }

        public bool Clear(int index)
        {
            if (index < 0 || index >= Capacity) return false;
            if (!Write(index, new Entry())) return false;
            DeletePhoto(index);
            return true;
        }

        // ───────────── 사진: JSON 옆에 칸마다 PNG 하나(avatar_outfits_0.png …) ─────────────

        public bool SetPhoto(int index, byte[] png)
        {
            if (png == null || png.Length == 0 || index < 0 || index >= Capacity || string.IsNullOrEmpty(path)) return false;
            string target = PhotoPath(index);
            string temp = target + TempSuffix;
            try
            {
                string directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllBytes(temp, png);
                if (File.Exists(target)) File.Replace(temp, target, null);
                else File.Move(temp, target);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[DressOutfitFile] 코디 사진을 저장하지 못했습니다: {target} ({e.Message})");
                return false;
            }
        }

        public byte[] GetPhoto(int index)
        {
            if (index < 0 || index >= Capacity || string.IsNullOrEmpty(path)) return null;
            string target = PhotoPath(index);
            try
            {
                return File.Exists(target) ? File.ReadAllBytes(target) : null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[DressOutfitFile] 코디 사진을 읽지 못했습니다: {target} ({e.Message})");
                return null;
            }
        }

        private void DeletePhoto(int index)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string target = PhotoPath(index);
                if (File.Exists(target)) File.Delete(target);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[DressOutfitFile] 코디 사진을 지우지 못했습니다: {path} ({e.Message})");
            }
        }

        private string PhotoPath(int index)
        {
            string directory = Path.GetDirectoryName(path) ?? "";
            return Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(path)}_{index}.png");
        }

        private Entry EntryAt(int index)
        {
            if (index < 0 || index >= Capacity) return null;
            Load();
            return index < data.slots.Count ? data.slots[index] : null;
        }

        private bool Write(int index, Entry entry)
        {
            Load();
            var next = new Data { version = data.version, slots = new List<Entry>(data.slots) };
            while (next.slots.Count < Capacity) next.slots.Add(new Entry());
            next.slots[index] = entry;
            if (!TrySave(next)) return false;
            data = next;
            return true;
        }

        private void Load()
        {
            if (data != null) return;
            data = new Data();
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                var loaded = JsonUtility.FromJson<Data>(File.ReadAllText(path));
                if (loaded?.slots != null) data = loaded;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                Debug.LogWarning($"[DressOutfitFile] 내 코디 파일을 읽지 못해 빈 칸으로 시작합니다: {path} ({e.Message})");
            }
            foreach (var entry in data.slots)
            {
                if (entry?.preset == null) continue;
                // 빠진 필드를 채운다(TryParse 와 같은 정리).
                if (DressPreset.TryParse(entry.preset.ToJson(), out var clean)) entry.preset = clean;
            }
        }

        private bool TrySave(Data value)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string temp = path + TempSuffix;
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(temp, JsonUtility.ToJson(value, true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[DressOutfitFile] 내 코디를 저장하지 못했습니다: {path} ({e.Message})");
                try
                {
                    if (File.Exists(temp)) File.Delete(temp);
                }
                catch (Exception cleanup) when (cleanup is IOException || cleanup is UnauthorizedAccessException)
                {
                    // 다음 저장이 덮어쓴다.
                }
                return false;
            }
        }

        private static DressPreset Clone(DressPreset preset)
            => DressPreset.TryParse(preset.ToJson(), out var copy) ? copy : null;
    }
}
