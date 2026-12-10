using System;
using System.IO;
using UnityEngine;

namespace AvatarDress.Demo
{
    /// <summary>
    /// 아바타 프리셋을 파일로 저장하고 읽는다. 꾸미기 데모와 마을 데모가 같은 파일을 쓴다.
    ///   저장: 임시 파일에 다 쓴 뒤 교체한다. 쓰는 도중 꺼져도 기존 파일은 깨지지 않는다.
    ///   실패: 입출력 오류는 던지지 않고 경고를 남긴 뒤 false. 저장 실패로 게임이 멈추지 않게 한다.
    /// 런타임(AvatarDress)은 JSON 문자열만 다루고, 어디에 둘지는 이 클래스처럼 게임 쪽이 정한다.
    /// </summary>
    public static class DressPresetFile
    {
        private const string TempSuffix = ".tmp";

        /// <summary>데모 프리셋 파일 위치.</summary>
        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "avatar_preset.json");

        /// <summary>파일이 없거나, 읽지 못했거나, 내용이 깨졌으면 false.</summary>
        public static bool TryLoad(string path, out DressPreset preset)
        {
            preset = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

            string json;
            try
            {
                json = File.ReadAllText(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[DressPresetFile] 프리셋 파일을 읽지 못해 기본 구성으로 시작합니다: {path} ({e.Message})");
                return false;
            }

            if (DressPreset.TryParse(json, out preset)) return true;
            Debug.LogWarning($"[DressPresetFile] 프리셋 파일이 깨져 있어 기본 구성으로 시작합니다: {path}");
            return false;
        }

        /// <summary>저장에 성공하면 true. 실패하면 기존 파일을 그대로 두고 false.</summary>
        public static bool TrySave(string path, DressPreset preset)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path is empty.", nameof(path));
            if (preset == null) throw new ArgumentNullException(nameof(preset));

            string temp = path + TempSuffix;
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                File.WriteAllText(temp, preset.ToJson(pretty: true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[DressPresetFile] 프리셋을 저장하지 못했습니다: {path} ({e.Message})");
                TryDelete(temp);
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 임시 파일 정리는 다음 저장이 덮어쓰므로 실패해도 괜찮다.
            }
        }
    }
}
