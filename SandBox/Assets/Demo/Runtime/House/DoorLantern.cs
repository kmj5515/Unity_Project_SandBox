using UnityEngine;

namespace Demo
{
    /// <summary>
    /// 문 옆 랜턴. 평소에는 꺼져 있다가(유리가 어둡고 조명 없음) 플레이어가 문 앞에 서면 <see cref="DoorInteractor"/>가
    /// <see cref="Lit"/>을 켜서 불이 들어온다. 켜고 끌 때 짧게 밝기가 오르내린다.
    /// 유리는 마을 랜턴과 머티리얼을 같이 쓰므로 프로퍼티 블록으로 이 랜턴만 어둡게 한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DoorLantern : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Light lampLight;
        [SerializeField] private Renderer lampRenderer;
        [Tooltip("lampRenderer 에서 유리 머티리얼의 순번")]
        [SerializeField, Min(0)] private int glassIndex = 1;
        [Tooltip("켜졌을 때 조명 밝기")]
        [SerializeField, Min(0f)] private float intensity = 3f;
        [Tooltip("켜지고 꺼지는 데 걸리는 시간(초)")]
        [SerializeField, Min(0.01f)] private float fadeSeconds = 0.25f;

        private MaterialPropertyBlock block;
        private Color litBase, litEmission;
        private float level; // 0 = 꺼짐, 1 = 켜짐

        /// <summary>켤지 여부. 바꾸면 fadeSeconds 동안 서서히 바뀐다.</summary>
        public bool Lit { get; set; }

        /// <summary>에디터 배치 도구용.</summary>
        public void Configure(Light light, Renderer renderer, int glassMaterialIndex)
        {
            lampLight = light;
            lampRenderer = renderer;
            glassIndex = glassMaterialIndex;
        }

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            var glass = GlassMaterial;
            if (glass != null)
            {
                litBase = glass.HasProperty(BaseColorId) ? glass.GetColor(BaseColorId) : Color.white;
                litEmission = glass.HasProperty(EmissionColorId) ? glass.GetColor(EmissionColorId) : Color.black;
            }
            Apply(0f);
        }

        private Material GlassMaterial =>
            lampRenderer != null && glassIndex < lampRenderer.sharedMaterials.Length ? lampRenderer.sharedMaterials[glassIndex] : null;

        private void Update()
        {
            float goal = Lit ? 1f : 0f;
            if (Mathf.Approximately(level, goal)) return;
            Apply(Mathf.MoveTowards(level, goal, Time.unscaledDeltaTime / fadeSeconds));
        }

        private void Apply(float value)
        {
            level = value;
            if (lampLight != null)
            {
                lampLight.intensity = intensity * level;
                lampLight.enabled = level > 0f;
            }
            if (lampRenderer == null || GlassMaterial == null) return;
            // 꺼진 유리: 바탕색을 어둡게, 발광 없음. 켜지면 머티리얼 원래 값.
            lampRenderer.GetPropertyBlock(block, glassIndex);
            block.SetColor(BaseColorId, Color.Lerp(litBase * 0.35f, litBase, level));
            block.SetColor(EmissionColorId, litEmission * level);
            lampRenderer.SetPropertyBlock(block, glassIndex);
        }
    }
}
