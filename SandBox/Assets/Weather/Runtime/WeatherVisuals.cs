using UnityEngine;

namespace Weather
{
    /// <summary>
    /// 날씨 상태를 화면에 옮긴다: 해(Directional Light) 각도·색, 주변광, 안개, 하늘 밝기, 비·눈 파티클, 번개 번쩍임.
    /// 파티클은 실행할 때 코드로 만들어 카메라를 따라다닌다(아티스트가 따로 준비할 에셋 없음).
    /// 셰이더에서 쓰라고 전역 값 _WeatherWetness, _WeatherSnowCover(0~1)도 넣는다.
    /// 플레이 중에만 돈다. 씬 설정(RenderSettings)은 플레이가 끝나면 원래대로 돌아간다.
    /// </summary>
    [RequireComponent(typeof(WeatherDirector))]
    public sealed class WeatherVisuals : MonoBehaviour
    {
        private static readonly int WetnessId = Shader.PropertyToID("_WeatherWetness");
        private static readonly int SnowCoverId = Shader.PropertyToID("_WeatherSnowCover");
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");

        [Tooltip("해/달로 쓸 Directional Light. 비우면 씬의 첫 Directional Light.")]
        [SerializeField] private Light sun;
        [Tooltip("비·눈이 따라다닐 대상. 비우면 메인 카메라.")]
        [SerializeField] private Transform follow;

        [Header("비·눈")]
        [Min(0)] [SerializeField] private int maxRainPerSecond = 6000;
        [Min(0)] [SerializeField] private int maxSnowPerSecond = 1500;
        [Tooltip("카메라 주변 몇 m 안에 내릴지(가로·세로).")]
        [Min(1f)] [SerializeField] private float area = 36f;
        [Tooltip("카메라 위 몇 m에서 떨어지기 시작할지.")]
        [Min(1f)] [SerializeField] private float height = 14f;

        [Header("번개")]
        [Min(0f)] [SerializeField] private float flashSeconds = 0.35f;
        [Min(0f)] [SerializeField] private float flashIntensity = 3f;

        private WeatherDirector director;
        private ParticleSystem rain;
        private ParticleSystem snow;
        private Material skybox;
        // 실행 중에 만든 머티리얼·텍스처. 씬을 나갈 때 함께 지운다(안 지우면 씬을 오갈 때마다 쌓인다).
        private readonly System.Collections.Generic.List<Object> generated = new();
        private float flash;

        /// <summary>
        /// 지붕 아래(집 안 등)면 true. 비·눈을 그치고 이미 내리던 알갱이도 지운다. 해·안개·하늘은 그대로 간다.
        /// 누가 지붕 아래인지 판단하는지는 게임 쪽이 정한다.
        /// </summary>
        public bool Sheltered
        {
            get => sheltered;
            set
            {
                if (sheltered == value) return;
                sheltered = value;
                if (!value) return;
                if (rain != null) rain.Clear();
                if (snow != null) snow.Clear();
            }
        }

        private bool sheltered;

        public void Configure(Light sunLight, Transform followTarget)
        {
            sun = sunLight;
            follow = followTarget;
        }

        private void Awake() => director = GetComponent<WeatherDirector>();

        private void OnEnable()
        {
            if (director != null) director.Lightning += OnLightning;
        }

        private void OnDisable()
        {
            if (director != null) director.Lightning -= OnLightning;
        }

        private void Start()
        {
            if (sun == null) sun = FindSun();
            if (sun != null) RenderSettings.sun = sun;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            // 하늘 머티리얼 에셋을 직접 바꾸지 않도록 복사본을 쓴다.
            if (RenderSettings.skybox != null && RenderSettings.skybox.HasProperty(ExposureId))
            {
                skybox = new Material(RenderSettings.skybox) { name = RenderSettings.skybox.name + " (Weather)" };
                RenderSettings.skybox = skybox;
            }

            rain = CreatePrecipitation("Rain", snowLike: false);
            snow = CreatePrecipitation("Snow", snowLike: true);
        }

        private void OnDestroy()
        {
            if (skybox != null) Destroy(skybox);
            foreach (var obj in generated)
                if (obj != null) Destroy(obj);
            generated.Clear();
        }

        private void LateUpdate()
        {
            var state = director != null ? director.State : null;
            if (state == null) return;

            var sky = SkyModel.Evaluate(state.TimeOfDay, state.Season, state.Cloudiness, state.Precipitation);
            flash = Mathf.Max(0f, flash - Time.deltaTime);
            float flashAmount = flashSeconds > 0f ? Flicker(flash / flashSeconds) : 0f;

            if (sun != null)
            {
                sun.transform.rotation = sky.Rotation;
                sun.color = Color.Lerp(sky.LightColor, new Color(0.85f, 0.9f, 1f), flashAmount);
                sun.intensity = sky.LightIntensity + flashAmount * flashIntensity;
            }

            RenderSettings.ambientLight = sky.Ambient + Color.white * (0.6f * flashAmount);
            RenderSettings.fogColor = sky.Fog;
            RenderSettings.fogDensity = sky.FogDensity;
            if (skybox != null) skybox.SetFloat(ExposureId, sky.SkyExposure + flashAmount);

            Shader.SetGlobalFloat(WetnessId, state.Wetness);
            Shader.SetGlobalFloat(SnowCoverId, state.SnowCover);

            var target = follow != null ? follow : Camera.main != null ? Camera.main.transform : null;
            float open = sheltered ? 0f : 1f;
            UpdatePrecipitation(rain, target, state.IsRaining ? state.Precipitation * open : 0f, maxRainPerSecond, state.Wind * 9f);
            UpdatePrecipitation(snow, target, state.IsSnowing ? state.Precipitation * open : 0f, maxSnowPerSecond, state.Wind * 3f);
        }

        private void OnLightning(LightningStrike strike)
        {
            // 가까울수록 밝게.
            flash = flashSeconds * Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(0.3f, 3f, strike.DistanceKm));
        }

        /// <summary>1 → 0으로 줄며 두 번 깜빡이는 모양.</summary>
        private static float Flicker(float t)
        {
            if (t <= 0f) return 0f;
            float pulse = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f));
            return Mathf.Clamp01(t * 1.4f) * pulse;
        }

        private void UpdatePrecipitation(ParticleSystem system, Transform target, float amount, int maxPerSecond, float wind)
        {
            if (system == null) return;
            if (target != null) system.transform.position = target.position + Vector3.up * height;

            var emission = system.emission;
            emission.rateOverTime = amount * maxPerSecond;

            var velocity = system.velocityOverLifetime;
            velocity.x = new ParticleSystem.MinMaxCurve(wind * 0.8f, wind * 1.2f);
        }

        private ParticleSystem CreatePrecipitation(string label, bool snowLike)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            // Box 모양은 +Z로 쏘므로 아래를 보게 돌린다.
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = snowLike ? 12000 : 9000;
            main.startLifetime = snowLike ? 9f : 1.1f;
            main.startSpeed = snowLike ? new ParticleSystem.MinMaxCurve(1f, 2f) : new ParticleSystem.MinMaxCurve(16f, 20f);
            main.startSize = snowLike ? new ParticleSystem.MinMaxCurve(0.05f, 0.11f) : new ParticleSystem.MinMaxCurve(0.02f, 0.03f);
            main.startColor = snowLike ? new Color(1f, 1f, 1f, 0.9f) : new Color(0.75f, 0.8f, 0.9f, 0.45f);
            main.gravityModifier = snowLike ? 0.02f : 0.4f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(area, area, 0.1f);

            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            if (snowLike)
            {
                var noise = ps.noise;
                noise.enabled = true;
                noise.strength = 0.6f;
                noise.frequency = 0.4f;
                noise.scrollSpeed = 0.3f;
            }

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (snowLike)
            {
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
            else
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.05f;
                renderer.lengthScale = 1f;
            }
            var texture = snowLike ? SoftDot(32) : Streak(8, 32);
            var material = CreateMaterial(label, texture);
            generated.Add(texture);
            if (material != null) generated.Add(material);
            renderer.sharedMaterial = material;

            ps.Play();
            return ps;
        }

        // URP 파티클 셰이더. 코드로만 찾으므로 빌드에 들어가도록 Graphics 설정의 Always Included Shaders에 넣어 두었다.
        private static Material CreateMaterial(string label, Texture2D texture)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Particles/Standard Unlit");
            if (shader == null)
            {
                Debug.LogWarning($"[Weather] 파티클 셰이더를 찾지 못해 {label} 효과가 보이지 않습니다. " +
                                 "Graphics 설정의 Always Included Shaders에 'Universal Render Pipeline/Particles/Unlit'이 있는지 확인하세요.");
                return null;
            }

            var material = new Material(shader) { name = label + " (Weather)" };
            material.SetTexture("_BaseMap", texture);
            material.SetTexture("_MainTex", texture);
            // 반투명 알파 블렌드.
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        /// <summary>가운데가 진하고 가장자리로 갈수록 투명한 점(눈송이).</summary>
        private static Texture2D SoftDot(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - r) * (x - r) + (y - r) * (y - r)) / r;
                float a = Mathf.Clamp01(1f - d);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            texture.Apply(false, true);
            return texture;
        }

        /// <summary>세로로 긴 빗줄기. 양 끝과 좌우 가장자리가 흐려진다.</summary>
        private static Texture2D Streak(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float u = Mathf.Abs(x - (width - 1) * 0.5f) / ((width - 1) * 0.5f);
                float v = Mathf.Abs(y - (height - 1) * 0.5f) / ((height - 1) * 0.5f);
                float a = Mathf.Clamp01(1f - u) * Mathf.Clamp01(1f - v * v);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            texture.Apply(false, true);
            return texture;
        }

        private static Light FindSun()
        {
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional) return light;
            return null;
        }
    }
}
