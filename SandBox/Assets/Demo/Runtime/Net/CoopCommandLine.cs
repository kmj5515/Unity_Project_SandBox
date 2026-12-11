using System;
using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 명령줄로 같이 하기를 바로 시작한다(한 PC에서 창 여러 개로 시험할 때, 자동 점검용).
    ///   -coopHost              타이틀이 뜨면 새 게임으로 방을 연다
    ///   -coopJoin [주소]       타이틀이 뜨면 주소(기본 127.0.0.1)로 참가한다
    ///   -gameScene 이름        새 게임·방 열기가 여는 씬을 바꾼다
    ///   -coopQuitAfter 초      그 시간(실제 시간)이 지나면 게임을 끈다
    /// 예: SandBox.exe -coopHost -gameScene CoopTest / SandBox.exe -coopJoin 127.0.0.1:7777
    /// 명령은 한 번만 쓴다(같이 하다 타이틀로 돌아와도 다시 시작하지 않는다).
    /// </summary>
    public static class CoopCommandLine
    {
        public enum StartAction
        {
            None,
            Host,
            Join,
        }

        public readonly struct Command
        {
            public Command(StartAction action, string address, string gameScene, float quitAfterSeconds)
            {
                Kind = action;
                Address = address;
                GameScene = gameScene;
                QuitAfterSeconds = quitAfterSeconds;
            }

            public StartAction Kind { get; }
            public string Address { get; }
            public string GameScene { get; }

            /// <summary>0 이하면 끄지 않는다.</summary>
            public float QuitAfterSeconds { get; }
        }

        private static bool consumed;

        /// <summary>명령줄 인자를 읽는다. 모르는 인자는 무시한다(Unity 자체 인자와 섞여 온다).</summary>
        public static Command Parse(string[] args)
        {
            var action = StartAction.None;
            string address = null;
            string scene = null;
            float quitAfter = 0f;
            if (args == null) return new Command(action, null, null, 0f);

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                string next = i + 1 < args.Length && !args[i + 1].StartsWith("-", StringComparison.Ordinal) ? args[i + 1] : null;
                if (Is(arg, "-coopHost")) action = StartAction.Host;
                else if (Is(arg, "-coopJoin"))
                {
                    action = StartAction.Join;
                    address = next ?? NetSession.DefaultAddress;
                    if (next != null) i++;
                }
                else if (Is(arg, "-gameScene") && next != null)
                {
                    scene = next;
                    i++;
                }
                else if (Is(arg, "-coopQuitAfter") && next != null)
                {
                    if (float.TryParse(next, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds))
                        quitAfter = seconds;
                    i++;
                }
            }
            return new Command(action, address, scene, quitAfter);
        }

        /// <summary>이 실행의 명령. 시작 동작(방 열기·참가)은 처음 한 번만 돌려주고, 그다음부터는 None이다.</summary>
        public static Command TakeStartup()
        {
            var command = Parse(Environment.GetCommandLineArgs());
            if (consumed) return new Command(StartAction.None, null, command.GameScene, command.QuitAfterSeconds);
            consumed = true;
            if (command.Kind == StartAction.None) command = EditorAutoStart(command);
            return command;
        }

        /// <summary>에디터 자동 시작 설정 키(EditorPrefs라 메인 에디터와 MPPM 클론이 같이 본다).</summary>
        public const string EditorAutoStartKey = "Demo.Coop.EditorAutoStart";

        /// <summary>MPPM 클론(Library/VP 아래 가상 프로젝트)에서 도는지.</summary>
        public static bool IsPlayModeClone(string dataPath) =>
            dataPath != null && dataPath.Replace('\\', '/').Contains("/Library/VP/");

        // 에디터에서 자동 시작을 켜 두면 메인 에디터는 방을 열고, 클론은 기본 주소로 참가한다.
        private static Command EditorAutoStart(Command command)
        {
#if UNITY_EDITOR
            if (UnityEditor.EditorPrefs.GetBool(EditorAutoStartKey, false))
            {
                var action = IsPlayModeClone(Application.dataPath) ? StartAction.Join : StartAction.Host;
                return new Command(action, action == StartAction.Join ? NetSession.DefaultAddress : null, command.GameScene, command.QuitAfterSeconds);
            }
#endif
            return command;
        }

        /// <summary>-gameScene 값(없으면 null). 시작 동작을 쓰지 않고 읽기만 한다.</summary>
        public static string GameSceneOverride => Parse(Environment.GetCommandLineArgs()).GameScene;

        private static bool Is(string arg, string name) => string.Equals(arg, name, StringComparison.OrdinalIgnoreCase);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => consumed = false;

        // -coopQuitAfter: 시간이 지나면 끈다(같이 하는 중이면 방을 나간 뒤).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void ScheduleQuit()
        {
            float seconds = Parse(Environment.GetCommandLineArgs()).QuitAfterSeconds;
            if (seconds <= 0f) return;
            var go = new GameObject("CoopQuitTimer") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<QuitTimer>().Seconds = seconds;
        }

        private sealed class QuitTimer : MonoBehaviour
        {
            public float Seconds;

            private void Update()
            {
                if (Time.realtimeSinceStartup < Seconds) return;
                enabled = false;
                Debug.Log($"[Coop] -coopQuitAfter {Seconds}초: 종료합니다.");
                NetSession.Leave();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
