using System.Text;
using Unity.Collections;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 플레이어 동기화의 순수 계산(테스트 가능). 네트워크·씬 없이 돈다.
    ///   속도: 0~1을 <see cref="SpeedSteps"/>단계로 잘라 보낸다(걷는 동안 값이 흔들려도 매 틱 보내지 않게).
    ///   순간이동: 한 프레임에 있을 수 없는 거리를 움직이면 보간 없이 옮기라고 알린다(문 드나들기, 불러오기).
    ///   스폰 간격: 참가자는 스폰 주위 고리에 자리(슬롯)마다 다른 방향으로 선다. 호스트(슬롯 0)는 그대로.
    ///   옷차림: DressPreset JSON을 FixedString4096Bytes에 담는다. 넘치면 보내지 않는다(받는 쪽은 기본 옷).
    /// </summary>
    public static class PlayerSync
    {
        /// <summary>속도 단계 수. 0~SpeedSteps를 byte로 보낸다.</summary>
        public const int SpeedSteps = 20;

        /// <summary>이 거리보다 짧으면 순간이동으로 보지 않는다(m).</summary>
        public const float TeleportMinDistance = 2f;

        /// <summary>정상 이동으로 볼 최고 속도(m/s). 걷기 4.5 + 낙하·밀림 여유.</summary>
        public const float MaxPlausibleSpeed = 12f;

        /// <summary>참가자가 스폰에서 떨어져 서는 거리(m).</summary>
        public const float SpawnRadius = 1.6f;

        /// <summary>옷차림 JSON 최대 바이트(UTF-8). FixedString4096Bytes 용량.</summary>
        public static int MaxOutfitBytes => FixedString4096Bytes.UTF8MaxLengthInBytes;

        // ───── 속도 ─────

        public static byte QuantizeSpeed(float speed01) =>
            (byte)Mathf.RoundToInt(Mathf.Clamp01(float.IsNaN(speed01) ? 0f : speed01) * SpeedSteps);

        public static float DequantizeSpeed(byte quantized) => Mathf.Clamp01(quantized / (float)SpeedSteps);

        // ───── 보내기·따라가기 ─────

        /// <summary>위치를 보내는 최소 간격(초). 이보다 자주 바뀌어도 모아서 보낸다.</summary>
        public const float SendInterval = 0.05f;

        /// <summary>이보다 덜 움직였으면 보내지 않는다(m).</summary>
        public const float PositionEpsilon = 0.01f;

        /// <summary>이보다 덜 돌았으면 보내지 않는다(도).</summary>
        public const float YawEpsilon = 1f;

        /// <summary>받은 위치를 따라가는 빠르기(1/초). 클수록 바로 붙고, 작을수록 부드럽다.</summary>
        public const float FollowSharpness = 14f;

        /// <summary>
        /// 지난번 보낸 상태(last)에서 지금(current)으로 바꿔 보낼지. 들어오고 나감·순간이동·속도는 바로,
        /// 위치·방향은 <see cref="SendInterval"/>이 지났고 눈에 띄게 바뀌었을 때만.
        /// </summary>
        public static bool ShouldSendPose(in PlayerPose last, in PlayerPose current, float sinceLastSend)
        {
            if (last.Present != current.Present || last.Warp != current.Warp) return true;
            if (!current.Present) return false;
            if (sinceLastSend < SendInterval) return false;
            if (last.Speed != current.Speed) return true;
            if ((current.Position - last.Position).sqrMagnitude > PositionEpsilon * PositionEpsilon) return true;
            return Mathf.Abs(Mathf.DeltaAngle(last.Yaw, current.Yaw)) > YawEpsilon;
        }

        /// <summary>프레임 길이와 상관없이 같은 빠르기로 따라가는 보간 비율(0~1).</summary>
        public static float FollowFactor(float deltaTime, float sharpness = FollowSharpness) =>
            1f - Mathf.Exp(-sharpness * Mathf.Max(0f, deltaTime));

        // ───── 순간이동 ─────

        /// <summary>
        /// from → to를 deltaTime 동안 걸어서 갈 수 없으면 true.
        /// 프레임이 길게 멈췄을 때(로딩 등)를 위해 허용 거리는 시간에 비례해 늘지만, <see cref="TeleportMinDistance"/>보다 짧으면 늘 false.
        /// </summary>
        public static bool IsTeleport(Vector3 from, Vector3 to, float deltaTime)
        {
            float allowed = Mathf.Max(TeleportMinDistance, MaxPlausibleSpeed * Mathf.Max(0f, deltaTime) * 2f);
            return (to - from).sqrMagnitude > allowed * allowed;
        }

        // ───── 스폰 간격 ─────

        /// <summary>
        /// 슬롯(0 = 호스트)에 따른 스폰 기준 위치 오프셋(수평). 슬롯 0은 0.
        /// 참가자 슬롯 1~(maxPlayers-1)은 스폰 방향(yaw) 기준 오른쪽부터 고리를 고르게 나눈다.
        /// </summary>
        public static Vector3 SpawnOffset(int slot, float yawDegrees, float radius = SpawnRadius, int maxPlayers = NetSession.MaxPlayers)
        {
            if (slot <= 0 || radius <= 0f) return Vector3.zero;
            int seats = Mathf.Max(1, maxPlayers - 1);
            float angle = 90f + (slot - 1) % seats * (360f / seats);
            return Quaternion.Euler(0f, yawDegrees + angle, 0f) * Vector3.forward * radius;
        }

        /// <summary>
        /// 고리 위 후보 자리. attempt 0은 <see cref="SpawnOffset"/>, 그 뒤로는 같은 방향을 조금씩 돌리고 줄인다(자리가 막혔을 때).
        /// </summary>
        public static Vector3 SpawnCandidate(int slot, float yawDegrees, int attempt, float radius = SpawnRadius)
        {
            if (attempt <= 0) return SpawnOffset(slot, yawDegrees, radius);
            float turn = (attempt % 2 == 1 ? 1f : -1f) * 25f * ((attempt + 1) / 2);
            float shrink = Mathf.Max(0.5f, 1f - 0.15f * ((attempt + 1) / 2));
            return SpawnOffset(slot, yawDegrees + turn, radius * shrink);
        }

        /// <summary>쓰지 않은 가장 작은 슬롯(1부터, 0은 호스트). 다 차면 -1.</summary>
        public static int FreeSlot(int usedMask, int maxPlayers = NetSession.MaxPlayers)
        {
            for (int i = 1; i < maxPlayers; i++)
                if ((usedMask & (1 << i)) == 0) return i;
            return -1;
        }

        // ───── 표시 ─────

        /// <summary>이름표 글자. 슬롯 0은 "호스트", 나머지는 "플레이어 N"(N = 슬롯 + 1).</summary>
        public static string NameTagText(int slot) => slot <= 0 ? "호스트" : $"플레이어 {slot + 1}";

        public static string JoinedText(int slot) => $"{NameTagText(slot)} 님이 들어왔습니다";
        public static string LeftText(int slot) => $"{NameTagText(slot)} 님이 나갔습니다";

        private static readonly Color[] SlotColors =
        {
            new(0.95f, 0.78f, 0.30f), // 호스트: 노랑
            new(0.38f, 0.70f, 0.98f), // 파랑
            new(0.55f, 0.88f, 0.45f), // 초록
            new(0.96f, 0.50f, 0.62f), // 분홍
        };

        /// <summary>대신 보이는 캡슐·이름표 점 색.</summary>
        public static Color SlotColor(int slot) => SlotColors[((slot % SlotColors.Length) + SlotColors.Length) % SlotColors.Length];

        // ───── 옷차림 ─────

        /// <summary>
        /// JSON을 네트워크 문자열에 담는다. 비었으면 빈 값으로 true. 너무 크면 빈 값과 false(보내지 않는다).
        /// </summary>
        public static bool TryPackOutfit(string json, out FixedString4096Bytes packed)
        {
            packed = default;
            if (string.IsNullOrEmpty(json)) return true;
            if (Encoding.UTF8.GetByteCount(json) > MaxOutfitBytes) return false;
            return packed.CopyFrom(json) == CopyError.None;
        }

        /// <summary>네트워크 문자열 → JSON. 비었으면 null.</summary>
        public static string UnpackOutfit(in FixedString4096Bytes packed) => packed.Length == 0 ? null : packed.ToString();
    }
}
