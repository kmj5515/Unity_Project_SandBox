using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Demo.Net
{
    /// <summary>
    /// 같이 하기에서 사람마다 하나씩 생기는 존재. 접속하면 Netcode가 만든다(NetworkConfig.PlayerPrefab).
    /// 자기 PC의 씬 플레이어(PlayerMover)는 그대로 두고, 이 오브젝트가 그 위치·모습을 다른 사람에게 옮긴다.
    ///   자리(slot): 호스트가 정한다(호스트 0, 참가자는 비어 있는 가장 작은 번호). 이름표·색·스폰 자리에 쓴다.
    ///   주인 쪽: 내 씬 플레이어의 위치·방향·걷기 정도를 <see cref="PlayerPose"/>로, 옷차림을 JSON으로 올린다.
    ///            게임 씬에 들어오면 참가자는 스폰 둘레의 자기 자리로 비켜 선다.
    ///   다른 사람 쪽: 게임 씬에 있고 상대도 들어와 있으면 이 오브젝트 아래에 <see cref="RemoteAvatar"/>를 만들고,
    ///            받은 위치를 부드럽게 따라간다(순간이동이면 바로 옮긴다). 옷이 바뀌면 다시 입힌다.
    /// 씬이 바뀌어도 살아 있도록 DontDestroyOnLoad로 둔다. 아바타는 씬마다 새로 만든다(본·이름표가 씬에 딸려 있다).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetPlayer : NetworkBehaviour
    {
        private const int SpawnAttempts = 6;
        private const float GroundProbeHeight = 2f;
        private const float GroundProbeDepth = 5f;

        private static readonly List<NetPlayer> all = new();

        /// <summary>지금 방의 모든 사람(나 포함).</summary>
        public static IReadOnlyList<NetPlayer> All => all;

        private readonly NetworkVariable<int> slot = new(
            -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private readonly NetworkVariable<PlayerPose> pose = new(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<FixedString4096Bytes> outfit = new(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        // 지금 이야기 중인 NPC 번호(NpcTalker.IndexOf, 없으면 -1). 다른 사람 화면에서 그 NPC가 이 사람을 돌아보고 멈춘다.
        private readonly NetworkVariable<short> talkingTo = new(
            -1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private Demo.Pasture.NpcTalker shownTalkTarget;

        // 주인 쪽
        private PlayerPose lastSent;
        private float lastSentTime;
        private Vector3 lastMoverPosition;
        private bool hasLastMoverPosition;
        private byte warp;
        private PlayerOutfit watchedOutfit;

        // 다른 사람 쪽
        private RemoteAvatar avatar;
        private byte shownWarp;
        private float shownSpeed;

        /// <summary>자리 번호(0 = 호스트). 아직 모르면 -1.</summary>
        public int Slot => slot.Value;

        /// <summary>마지막으로 받은(주인이면 보낸) 상태.</summary>
        public PlayerPose Pose => pose.Value;

        /// <summary>다른 사람 쪽에 만든 아바타(없으면 null). 테스트·진단용.</summary>
        public RemoteAvatar Avatar => avatar;

        public override void OnNetworkSpawn()
        {
            DontDestroyOnLoad(gameObject);
            all.Add(this);
            if (IsServer) slot.Value = OwnerClientId == NetworkManager.ServerClientId ? 0 : PlayerSync.FreeSlot(UsedSlotMask());
            name = $"NetPlayer ({PlayerSync.NameTagText(slot.Value)})";

            CoopScene.Changed += OnSceneChanged;
            if (IsOwner)
            {
                Demo.Pasture.NpcTalker.LocalTalkingChanged += SendTalking;
                OnSceneChanged();
            }
            else
            {
                pose.OnValueChanged += OnPoseChanged;
                outfit.OnValueChanged += OnOutfitChanged;
                talkingTo.OnValueChanged += OnTalkingChanged;
                // 이미 게임 씬에 있는 사람에게만 알린다(막 들어온 사람에게 먼저 있던 사람들이 "들어왔다"고 뜨지 않게).
                if (CoopScene.IsActive) NameTagOverlay.Toast(PlayerSync.JoinedText(slot.Value));
                RefreshAvatar();
            }
        }

        public override void OnNetworkDespawn()
        {
            all.Remove(this);
            CoopScene.Changed -= OnSceneChanged;
            pose.OnValueChanged -= OnPoseChanged;
            outfit.OnValueChanged -= OnOutfitChanged;
            talkingTo.OnValueChanged -= OnTalkingChanged;
            Demo.Pasture.NpcTalker.LocalTalkingChanged -= SendTalking;
            WatchOutfit(null);
            bool leaving = NetworkManager == null || NetworkManager.ShutdownInProgress;
            if (!IsOwner && !leaving && CoopScene.IsActive) NameTagOverlay.Toast(PlayerSync.LeftText(slot.Value));
            DestroyAvatar();
        }

        private int UsedSlotMask()
        {
            int mask = 0;
            foreach (var p in all)
                if (p != this && p.slot.Value >= 0) mask |= 1 << p.slot.Value;
            return mask;
        }

        // ───── 씬 ─────

        private void OnSceneChanged()
        {
            if (IsOwner)
            {
                hasLastMoverPosition = false;
                WatchOutfit(CoopScene.Outfit);
                if (CoopScene.IsActive) TakeSpawnSeat(CoopScene.Mover);
                SendPose(force: true);
            }
            else
            {
                DestroyAvatar(); // 이전 씬의 본·이름표에 묶여 있으니 새로 만든다
                RefreshAvatar();
            }
        }

        // ───── 주인 쪽 ─────

        private void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) SendPose(force: false);
            else FollowPose();
        }

        private void SendPose(bool force)
        {
            var current = CaptureOwnPose();
            if (!force && !PlayerSync.ShouldSendPose(lastSent, current, Time.unscaledTime - lastSentTime)) return;
            if (force && current.Equals(pose.Value)) return;
            pose.Value = current;
            lastSent = current;
            lastSentTime = Time.unscaledTime;
        }

        private PlayerPose CaptureOwnPose()
        {
            var mover = CoopScene.Mover;
            if (mover == null) return new PlayerPose { Present = false, Warp = warp };

            var t = mover.transform;
            var position = t.position;
            if (hasLastMoverPosition && PlayerSync.IsTeleport(lastMoverPosition, position, Time.deltaTime)) warp++;
            lastMoverPosition = position;
            hasLastMoverPosition = true;
            return new PlayerPose
            {
                Present = true,
                Position = position,
                Yaw = t.eulerAngles.y,
                Speed = PlayerSync.QuantizeSpeed(mover.NormalizedSpeed),
                Warp = warp,
            };
        }

        // 참가자는 스폰(=호스트 자리)에 겹치지 않게 둘레의 자기 자리로 비켜 선다. 바닥이 없거나 막혔으면 다음 후보, 다 안 되면 그대로.
        private void TakeSpawnSeat(PlayerMover mover)
        {
            if (mover == null || slot.Value <= 0) return;
            var t = mover.transform;
            for (int attempt = 0; attempt < SpawnAttempts; attempt++)
            {
                var candidate = t.position + PlayerSync.SpawnCandidate(slot.Value, t.eulerAngles.y, attempt);
                if (!Physics.Raycast(candidate + Vector3.up * GroundProbeHeight, Vector3.down, out var hit,
                        GroundProbeDepth, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                var feet = hit.point;
                if (Physics.CheckCapsule(feet + Vector3.up * 0.5f, feet + Vector3.up * 1.5f, 0.3f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                GameSaveController.Teleport(t, feet, t.rotation);
                warp++;
                hasLastMoverPosition = false;
                return;
            }
        }

        private void SendTalking()
        {
            if (!IsOwner || !IsSpawned) return;
            short index = (short)Demo.Pasture.NpcTalker.IndexOf(Demo.Pasture.NpcTalker.LocalTalking);
            if (talkingTo.Value != index) talkingTo.Value = index;
        }

        private void WatchOutfit(PlayerOutfit target)
        {
            if (watchedOutfit == target) return;
            if (watchedOutfit != null) watchedOutfit.OutfitChanged -= SendOutfit;
            watchedOutfit = target;
            if (watchedOutfit == null) return;
            watchedOutfit.OutfitChanged += SendOutfit;
            if (watchedOutfit.IsDressed) SendOutfit();
        }

        private void SendOutfit()
        {
            if (!IsOwner || watchedOutfit == null) return;
            string json = watchedOutfit.CurrentPresetJson;
            if (!PlayerSync.TryPackOutfit(json, out var packed))
            {
                Debug.LogWarning($"[Coop] 옷차림이 너무 커서 보내지 않습니다({json?.Length}자). 다른 사람에게는 기본 옷으로 보입니다.", this);
                packed = default;
            }
            if (!packed.Equals(outfit.Value)) outfit.Value = packed;
        }

        // ───── 다른 사람 쪽 ─────

        private void OnPoseChanged(PlayerPose previous, PlayerPose current)
        {
            if (previous.Present != current.Present) RefreshAvatar();
        }

        private void OnTalkingChanged(short previous, short current) => ShowTalking();

        // 아바타가 있을 때(같은 씬)만 그 NPC에 "이 사람이 이야기 중"을 건다. 씬이 바뀌면 NPC도 새로 생기므로 다시 건다.
        private void ShowTalking()
        {
            var want = avatar != null ? Demo.Pasture.NpcTalker.ByIndex(talkingTo.Value) : null;
            if (want == shownTalkTarget) return;
            if (shownTalkTarget != null) shownTalkTarget.SetRemoteListener(this, null);
            shownTalkTarget = want;
            if (shownTalkTarget != null) shownTalkTarget.SetRemoteListener(this, transform);
        }

        private void OnOutfitChanged(FixedString4096Bytes previous, FixedString4096Bytes current)
        {
            if (avatar != null) avatar.SetOutfit(PlayerSync.UnpackOutfit(current));
        }

        private void RefreshAvatar()
        {
            bool want = CoopScene.IsActive && pose.Value.Present;
            if (!want)
            {
                DestroyAvatar();
                return;
            }
            if (avatar != null) return;

            SnapToPose();
            avatar = RemoteAvatar.Create(transform, slot.Value, () => shownSpeed);
            avatar.SetOutfit(PlayerSync.UnpackOutfit(outfit.Value));
            Demo.Pasture.PlayerPresence.AddRemote(transform); // 목장 동물·마을 사람이 이 사람도 보고 비켜 선다(호스트에서)
            ShowTalking();
        }

        private void FollowPose()
        {
            if (avatar == null) return;
            var target = pose.Value;
            shownSpeed = PlayerSync.DequantizeSpeed(target.Speed);
            if (target.Warp != shownWarp)
            {
                SnapToPose();
                return;
            }
            float k = PlayerSync.FollowFactor(Time.deltaTime);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, target.Position, k),
                Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, target.Yaw, 0f), k));
        }

        private void SnapToPose()
        {
            var target = pose.Value;
            transform.SetPositionAndRotation(target.Position, Quaternion.Euler(0f, target.Yaw, 0f));
            shownWarp = target.Warp;
        }

        private void DestroyAvatar()
        {
            if (avatar != null) Destroy(avatar.gameObject);
            avatar = null;
            Demo.Pasture.PlayerPresence.RemoveRemote(transform);
            ShowTalking(); // 아바타가 없으면 걸어 둔 NPC에서 뗀다
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => all.Clear();
    }
}
