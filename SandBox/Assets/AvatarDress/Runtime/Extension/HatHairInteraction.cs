using System;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 모자를 쓰면 머리카락을 블렌드셰이프로 눌러주고 셰이더 플래그를 켠다.
    /// 모자 아이템에 noScalingTag 가 있으면 누르지 않는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AvatarDress/Interactions/Hat-Hair", fileName = "HatHairInteraction")]
    public sealed class HatHairInteraction : SlotInteraction
    {
        [SerializeField] private SlotDefinition hatSlot;
        [SerializeField] private SlotDefinition hairSlot;
        [SerializeField] private string noScalingTag = "NoHairScaling";
        [SerializeField] private string blendShapeName = "HatPress";
        [SerializeField] private float pressedWeight = 100f;
        [SerializeField] private string shaderFlag = "_UseHat";

        [NonSerialized] private MaterialPropertyBlock block;

        public override void Evaluate(IDressState state)
        {
            if (!state.TryGetEquipped(hairSlot, out var hair) || hair.Piece == null) return;

            bool press = state.TryGetEquipped(hatSlot, out var hat) && !hat.Definition.HasTag(noScalingTag);
            block ??= new MaterialPropertyBlock();
            int flagId = Shader.PropertyToID(shaderFlag);

            foreach (var r in hair.Piece.Renderers)
            {
                if (r == null) continue;

                int index = r.sharedMesh != null ? r.sharedMesh.GetBlendShapeIndex(blendShapeName) : -1;
                if (index >= 0) r.SetBlendShapeWeight(index, press ? pressedWeight : 0f);

                r.GetPropertyBlock(block);
                block.SetFloat(flagId, press ? 1f : 0f);
                r.SetPropertyBlock(block);
            }
        }
    }
}
