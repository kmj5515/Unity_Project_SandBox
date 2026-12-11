using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Demo
{
    /// <summary>지금 판이 혼자인지, 방을 연 쪽(호스트)인지, 들어간 쪽(참가자)인지.</summary>
    public enum SessionMode
    {
        Single,
        Host,
        Client,
    }

    /// <summary>방 열기·참가 결과. 성공하면 Scene에 열어야 할 게임 씬 이름이 있다.</summary>
    public readonly struct CoopResult
    {
        private CoopResult(bool ok, string scene, string error)
        {
            Ok = ok;
            Scene = scene;
            Error = error;
        }

        public bool Ok { get; }
        public string Scene { get; }
        public string Error { get; }

        public static CoopResult Success(string scene) => new(true, scene, null);
        public static CoopResult Fail(string error) => new(false, null, error);
    }

    /// <summary>
    /// 같이 하기(네트워크)를 실제로 여는 쪽. Demo 어셈블리는 네트워크 라이브러리를 모르고 이 인터페이스만 본다.
    /// 구현(Demo.Net, Netcode for GameObjects)은 시작할 때 <see cref="NetSession.RegisterLauncher"/>로 등록한다.
    /// </summary>
    public interface ICoopLauncher
    {
        /// <summary>방을 연다. 성공하면 참가자들이 같은 gameScene을 연다.</summary>
        UniTask<CoopResult> HostAsync(string gameScene, ushort port, CancellationToken token);

        /// <summary>방에 들어간다. 연결되고 호스트가 알려 준 게임 씬 이름을 받으면 끝난다.</summary>
        UniTask<CoopResult> JoinAsync(string address, ushort port, CancellationToken token);

        /// <summary>방을 닫거나 나간다. 열려 있지 않으면 아무것도 하지 않는다.</summary>
        void Leave();
    }

    /// <summary>
    /// 같이 하기 상태. 혼자 하는 코드는 여기만 보고 동작을 바꾼다.
    ///   일시 정지: 같이 할 때는 시간을 멈추지 않는다(<see cref="GamePause"/>).
    ///   저장: 세계(날씨·계절·시간)는 호스트만 저장한다. 참가자의 옷차림은 각자 PC의 모습 파일에 남는다.
    ///   끊김: 예기치 않게 끊기면 <see cref="LastDisconnectReason"/>을 남기고 타이틀로 돌아간다(<see cref="CoopDisconnectWatcher"/>).
    /// </summary>
    public static class NetSession
    {
        public const ushort DefaultPort = 7777;
        public const string DefaultAddress = "127.0.0.1";
        public const int MaxPlayers = 4;

        public static SessionMode Mode { get; private set; } = SessionMode.Single;
        public static bool IsMultiplayer => Mode != SessionMode.Single;
        public static bool IsHost => Mode == SessionMode.Host;
        public static bool IsClient => Mode == SessionMode.Client;

        /// <summary>세계를 저장해도 되는지(혼자이거나 호스트).</summary>
        public static bool CanSaveWorld => Mode != SessionMode.Client;

        /// <summary>등록된 구현. 없으면 같이 하기 메뉴를 숨긴다.</summary>
        public static ICoopLauncher Launcher { get; private set; }

        /// <summary>마지막으로 끊긴 이유(타이틀이 한 번 보여 주고 비운다). 스스로 나간 경우는 null.</summary>
        public static string LastDisconnectReason { get; set; }

        /// <summary>모드가 바뀔 때.</summary>
        public static event Action<SessionMode> ModeChanged;

        /// <summary>스스로 나간 게 아니라 끊겼을 때(이유). 모드는 이미 Single로 돌아간 뒤다.</summary>
        public static event Action<string> Disconnected;

        public static void RegisterLauncher(ICoopLauncher launcher) => Launcher = launcher;

        /// <summary>구현이 연결 상태가 바뀔 때 부른다.</summary>
        public static void SetMode(SessionMode mode)
        {
            if (mode == Mode) return;
            Mode = mode;
            ModeChanged?.Invoke(mode);
        }

        /// <summary>구현이 예기치 않게 끊겼을 때 부른다.</summary>
        public static void ReportDisconnected(string reason)
        {
            SetMode(SessionMode.Single);
            LastDisconnectReason = string.IsNullOrEmpty(reason) ? "연결이 끊겼습니다." : reason;
            Disconnected?.Invoke(LastDisconnectReason);
        }

        /// <summary>스스로 나간다(타이틀로, 종료). 끊김 알림은 오지 않는다.</summary>
        public static void Leave()
        {
            if (!IsMultiplayer) return;
            SetMode(SessionMode.Single);
            Launcher?.Leave();
        }

        /// <summary>
        /// "호스트" 또는 "호스트:포트"를 나눈다. 비면 <see cref="DefaultAddress"/>, 포트가 없으면 <see cref="DefaultPort"/>.
        /// IPv6는 "[::1]:7777"처럼 대괄호로 감싼다. 잘못되면 false와 화면에 띄울 이유.
        /// </summary>
        public static bool TryParseAddress(string text, out string host, out ushort port, out string error)
        {
            host = DefaultAddress;
            port = DefaultPort;
            error = null;
            text = text?.Trim() ?? "";
            if (text.Length == 0) return true;

            string portText = null;
            if (text.StartsWith("[", StringComparison.Ordinal))
            {
                int close = text.IndexOf(']');
                if (close < 0)
                {
                    error = "주소의 대괄호가 닫히지 않았습니다.";
                    return false;
                }
                host = text.Substring(1, close - 1);
                string rest = text.Substring(close + 1);
                if (rest.Length > 0)
                {
                    if (rest[0] != ':')
                    {
                        error = "주소 형식이 올바르지 않습니다.";
                        return false;
                    }
                    portText = rest.Substring(1);
                }
            }
            else
            {
                int colon = text.LastIndexOf(':');
                // 콜론이 여러 개면 대괄호 없는 IPv6로 보고 포트 없이 쓴다.
                if (colon >= 0 && text.IndexOf(':') == colon)
                {
                    host = text.Substring(0, colon);
                    portText = text.Substring(colon + 1);
                }
                else host = text;
            }

            host = host.Trim();
            if (host.Length == 0 || host.IndexOf(' ') >= 0)
            {
                error = "주소를 입력해 주세요.";
                return false;
            }
            if (portText != null && (!ushort.TryParse(portText, out port) || port == 0))
            {
                error = "포트는 1~65535 사이 숫자여야 합니다.";
                return false;
            }
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Mode = SessionMode.Single;
            LastDisconnectReason = null;
            ModeChanged = null;
            Disconnected = null;
            // Launcher는 구현이 BeforeSceneLoad에서 다시 등록한다.
            Launcher = null;
        }
    }
}
