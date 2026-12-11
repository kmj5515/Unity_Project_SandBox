using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Demo.Pasture
{
    /// <summary>돌아다니는 것(마을 사람·목장 동물) 하나의 순간 상태. 같이 하기에서 호스트가 보내고 참가자가 따라간다.</summary>
    public struct AmbientState
    {
        public Vector3 Position;
        public float Yaw;
        /// <summary>동작. 마을 사람은 애니메이터 Speed×255, 동물은 <see cref="PastureActivity"/>.</summary>
        public byte Anim;
    }

    /// <summary>돌아다니는 것. 호스트(또는 혼자)는 스스로 움직이고, 참가자는 받은 상태를 따라간다.</summary>
    public interface IAmbientActor
    {
        Transform transform { get; }
        AmbientState Capture();
        void Follow(in AmbientState state);
    }

    /// <summary>
    /// 같이 하기에서 돌아다니는 것들을 맞추는 등록부. 순서는 씬 계층 경로로 정해서 모든 PC에서 같다(같은 씬이므로).
    /// <see cref="IsFollower"/>가 켜지면(참가자) 각자 판단으로 움직이지 않고 <see cref="IAmbientActor.Follow"/>로 받은 대로 따라간다.
    /// 실제 송수신은 Demo.Net의 NetAmbient가 한다. 혼자 할 때는 아무 일도 하지 않는다.
    /// </summary>
    public static class AmbientSync
    {
        private static readonly List<IAmbientActor> actors = new();
        private static readonly List<IAmbientActor> ordered = new();
        private static bool dirty;

        /// <summary>참가자면 true(호스트가 보낸 상태를 따라간다).</summary>
        public static bool IsFollower { get; set; }

        public static void Register(IAmbientActor actor)
        {
            if (actor == null || actors.Contains(actor)) return;
            actors.Add(actor);
            dirty = true;
        }

        public static void Unregister(IAmbientActor actor)
        {
            if (actors.Remove(actor)) dirty = true;
        }

        /// <summary>모든 PC에서 같은 순서인 목록.</summary>
        public static IReadOnlyList<IAmbientActor> Ordered
        {
            get
            {
                if (!dirty) return ordered;
                ordered.Clear();
                ordered.AddRange(actors);
                ordered.Sort((a, b) => string.CompareOrdinal(StableKey(a.transform), StableKey(b.transform)));
                dirty = false;
                return ordered;
            }
        }

        /// <summary>씬 안 계층 경로(이름#형제순서/...). 같은 씬이면 PC마다 같다.</summary>
        public static string StableKey(Transform t)
        {
            if (t == null) return "";
            var parts = new List<string>();
            for (var x = t; x != null; x = x.parent) parts.Add(x.name + "#" + x.GetSiblingIndex().ToString("D3"));
            parts.Reverse();
            var sb = new StringBuilder(t.gameObject.scene.name).Append(':');
            sb.Append(string.Join("/", parts));
            return sb.ToString();
        }

        /// <summary>받은 상태로 다가가는 비율(프레임 독립).</summary>
        public static float FollowFactor(float dt) => 1f - Mathf.Exp(-10f * Mathf.Max(0f, dt));

        /// <summary>이만큼 넘게 떨어져 있으면 미끄러지지 않고 바로 옮긴다(처음 받았을 때 등).</summary>
        public const float SnapDistance = 3f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            actors.Clear();
            ordered.Clear();
            dirty = false;
            IsFollower = false;
        }
    }

    /// <summary>
    /// 마을에 있는 플레이어들의 위치: 내 캐릭터(PlayerMover)와 같이 하기의 다른 사람 아바타.
    /// 목장 동물·마을 사람이 "누군가 가까이 오면" 비켜 설 때 쓴다(호스트가 모두를 보고 판단하면 그 결과가 참가자에게 간다).
    /// </summary>
    public static class PlayerPresence
    {
        private static readonly List<Transform> remotes = new();
        private static Transform local;
        private static float nextLocalLookup;

        public static void AddRemote(Transform t)
        {
            if (t != null && !remotes.Contains(t)) remotes.Add(t);
        }

        public static void RemoveRemote(Transform t) => remotes.Remove(t);

        /// <summary>from에서 가장 가까운 플레이어. 아무도 없으면 false.</summary>
        public static bool TryNearest(Vector3 from, out Vector3 position)
        {
            if (local == null && Time.unscaledTime >= nextLocalLookup)
            {
                nextLocalLookup = Time.unscaledTime + 1f;
                var mover = Object.FindAnyObjectByType<PlayerMover>();
                if (mover != null) local = mover.transform;
            }

            position = default;
            float best = float.PositiveInfinity;
            if (local != null) Consider(local.position, from, ref best, ref position);
            for (int i = remotes.Count - 1; i >= 0; i--)
            {
                if (remotes[i] == null)
                {
                    remotes.RemoveAt(i);
                    continue;
                }
                Consider(remotes[i].position, from, ref best, ref position);
            }
            return !float.IsPositiveInfinity(best);
        }

        private static void Consider(Vector3 p, Vector3 from, ref float best, ref Vector3 position)
        {
            var d = p - from;
            d.y = 0f;
            float sq = d.sqrMagnitude;
            if (sq < best)
            {
                best = sq;
                position = p;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            remotes.Clear();
            local = null;
            nextLocalLookup = 0f;
        }
    }
}
