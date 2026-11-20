using System;
using System.Collections.Generic;
using UnityEngine;

namespace AvatarDress
{
    /// <summary>
    /// 장착 아이템들의 HideMask 텍스처를 하나의 RenderTexture 로 합성해 바디 머티리얼에 넣는다.
    /// (옷 아래로 피부가 뚫고 나오는 것을 셰이더에서 clip 하기 위한 마스크)
    /// 특정 슬롯(상의·하의·신발 등)을 가정하지 않고, 마스크를 내는 슬롯이 몇 개든 목록으로 받아 합성한다.
    /// </summary>
    [Serializable]
    public sealed class HideMaskCompositor
    {
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private string maskProperty = "_HideMask";
        [Tooltip("max 블렌딩으로 마스크를 누적하는 머티리얼 (Blit 용)")]
        [SerializeField] private Material mergeMaterial;
        [SerializeField] private int resolution = 512;

        [NonSerialized] private RenderTexture target;
        [NonSerialized] private MaterialPropertyBlock block;

        public bool IsConfigured => bodyRenderer != null && mergeMaterial != null;

        /// <summary>
        /// masks 를 합성해 bodyRenderer 의 maskProperty 로 설정한다. masks 가 비어 있으면 마스크를 제거한다.
        /// 검정으로 지운 RenderTexture 에 각 마스크를 max 블렌드로 누적하고,
        /// MaterialPropertyBlock 으로 넣는다(sharedMaterial 을 건드리지 않는다).
        /// </summary>
        public void Apply(IReadOnlyList<Texture> masks)
        {
            if (!IsConfigured) return;

            block ??= new MaterialPropertyBlock();
            bodyRenderer.GetPropertyBlock(block);

            if (masks == null || masks.Count == 0)
            {
                block.SetTexture(maskProperty, Texture2D.blackTexture);
                bodyRenderer.SetPropertyBlock(block);
                return;
            }

            if (target == null)
            {
                target = new RenderTexture(resolution, resolution, 0, RenderTextureFormat.R8) { name = "HideMask" };
                target.Create();
            }

            var previous = RenderTexture.active;
            RenderTexture.active = target;
            GL.Clear(false, true, Color.black);
            RenderTexture.active = previous;

            foreach (var mask in masks)
            {
                if (mask != null) Graphics.Blit(mask, target, mergeMaterial); // mergeMaterial 은 BlendOp Max
            }

            block.SetTexture(maskProperty, target);
            bodyRenderer.SetPropertyBlock(block);
        }

        public void Release()
        {
            if (target != null)
            {
                target.Release();
                SkeletonBinder.DestroySafe(target);
                target = null;
            }
        }
    }
}
