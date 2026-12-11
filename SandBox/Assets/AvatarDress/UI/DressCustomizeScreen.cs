using System;
using System.Collections.Generic;
using AssetLoader;
using Cysharp.Threading.Tasks;
using UiKit;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace AvatarDress.UI
{
    /// <summary>화면이 쓰는 데이터. 게임이 가진 에셋을 그대로 넘긴다.</summary>
    public sealed class DressCustomizeSetup
    {
        public DressCustomizeSetup(DressCatalog catalog, DressTabLayout tabLayout,
            DressColorPalette palette = null, DressRandomRules randomRules = null,
            DressOutfitCollection outfits = null, IDressOutfitStore outfitStore = null)
        {
            Catalog = catalog;
            TabLayout = tabLayout;
            Palette = palette;
            RandomRules = randomRules;
            Outfits = outfits;
            OutfitStore = outfitStore;
        }

        /// <summary>추천 코디와 코디 슬롯. 비우면 코디 그룹을 숨긴다.</summary>
        public DressOutfitCollection Outfits { get; }
        /// <summary>"내 코디" 저장 칸. 비우면 내 코디 탭을 숨긴다(추천 코디만).</summary>
        public IDressOutfitStore OutfitStore { get; }

        public DressCatalog Catalog { get; }
        public DressTabLayout TabLayout { get; }
        /// <summary>비우면 기본 색 목록을 쓴다.</summary>
        public DressColorPalette Palette { get; }
        /// <summary>비우면 랜덤 버튼을 숨긴다.</summary>
        public DressRandomRules RandomRules { get; }
    }

    /// <summary>
    /// 아바타 커스터마이징 화면(UI Toolkit).
    ///  - 왼쪽: 그룹 토글(옷/외형) + 슬롯 탭 + 썸네일 그리드 + 색/외형 옵션.
    ///  - 오른쪽: 씬 카메라로 아바타를 비춘다. 드래그 = 회전, 휠/핀치 = 확대.
    ///  - 완료: 현재 모습을 프리셋으로 만들어 <see cref="Finished"/> 로 넘긴다(저장은 게임이 한다).
    ///  - 돌아가기: 열 때 모습으로 되돌린다. 바뀐 게 있으면 먼저 확인을 받는다.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class DressCustomizeScreen : MonoBehaviour
    {
        [Tooltip("미리보기에 쓸 카메라. 비우면 Main Camera")]
        [SerializeField] private Camera previewCamera;
        [SerializeField] private DressPreviewSettings preview = new();

        [Header("글꼴")]
        [Tooltip("한글이 들어 있는 폰트 에셋. 비우면 아래 OS 글꼴에서 찾아 만든다")]
        [SerializeField] private FontAsset font;
        [SerializeField] private string[] osFontFamilies = { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" };

        [Header("화면")]
        [Tooltip("닫혀 있을 때 오른쪽 아래에 '옷 갈아입기' 버튼을 띄운다")]
        [SerializeField] private bool showOpenButtonWhenClosed = true;
        [Tooltip("피부색·체형 탭 이름. 아바타에 외형 파라미터가 있을 때 마지막 그룹 끝에 붙는다")]
        [SerializeField] private string bodyTabName = "피부·체형";
        [Tooltip("코디 그룹·탭 이름. 설정에 추천 코디가 있을 때 마지막 그룹으로 붙는다")]
        [SerializeField] private string outfitGroupName = "코디";
        [SerializeField] private string recommendedTabName = "추천 코디";
        [SerializeField] private string savedTabName = "내 코디";
        [Tooltip("내 코디 사진을 찍는 동안 아바타를 잠시 옮겨 둘 레이어. 씬에서 쓰지 않는 빈 레이어여야 한다")]
        [SerializeField, Range(0, 31)] private int photoLayer = 31;
        [Tooltip("썸네일 칸 높이(px, 기준 해상도 1920x1080)")]
        [SerializeField] private float cellSize = 132f;
        [Tooltip("썸네일 칸 최소 너비. 패널 너비를 이 값으로 나눠 열 수를 정한다")]
        [SerializeField] private float minCellWidth = 124f;

        /// <summary>완료를 눌렀을 때. 인자는 지금 모습의 프리셋.</summary>
        public event Action<DressPreset> Finished;
        /// <summary>돌아가기로 닫혔을 때(모습은 열기 전으로 되돌아간 상태).</summary>
        public event Action Returned;
        /// <summary>열렸을 때. 단축키·'옷 갈아입기' 버튼·코드 어느 경로로 열려도 온다.</summary>
        public event Action Opened;
        /// <summary>닫혔을 때. 완료·돌아가기·<see cref="Close"/> 어느 경로로 닫혀도 온다.</summary>
        public event Action Closed;

        public bool IsOpen { get; private set; }

        /// <summary>
        /// 지금 열어도 되는지(선택). false 면 <see cref="Open()"/>·'옷 갈아입기' 버튼이 무시된다.
        /// 화면 전환·컷신처럼 다른 쪽이 카메라를 쓰는 동안 열리지 않게 게임이 정한다. 비우면 항상 연다.
        /// </summary>
        public Func<bool> CanOpen { get; set; }

        private enum TabKind { Slot, Body, Recommended, Saved }

        private sealed class TabEntry
        {
            public TabKind Kind;
            public SlotDefinition Slot; // Kind == Slot 일 때만
            public Sprite Icon;
            public UiIconKind IconKind;
            public string Name;
            public Button Button;
        }

        private sealed class GroupEntry
        {
            public string Name;
            public UiIconKind IconKind;
            public readonly List<TabEntry> Tabs = new();
            public Button Button;
            public int LastTab;
        }

        // 화면 요소
        private VisualElement root, screen, preview_, groupToggle, gridHost, busyOverlay, confirmOverlay;
        private ScrollView tabsView, optionsView;
        private Label slotTitle, statusLabel;
        private Button returnButton, finishButton, openButton, randomOutfitButton, randomCharacterButton;
        private DressItemGrid grid;

        // 열려 있는 동안의 상태
        private DressController dress;
        private AvatarAppearance appearance;
        private IAssetProvider provider;
        private DressCustomizeSetup setup;
        private DressIconLoader icons;
        private DressPreviewRig rig;
        private DressPreset snapshot;
        private string snapshotJson;
        private readonly List<GroupEntry> groups = new();
        private GroupEntry currentGroup;
        private TabEntry currentTab;
        private readonly List<DressItemDefinition> entries = new();
        private readonly List<DressItemDefinition> iconItems = new();
        private readonly Dictionary<SlotDefinition, DressItemDefinition> pending = new();
        private readonly HashSet<DressItemDefinition> failed = new();
        private readonly Dictionary<int, Vector2> pointers = new();
        private readonly System.Random rng = new();
        private bool busy;
        private bool finishEnabled = true;

        private static FontAsset osFont;

        // ───────────────────────── 생명주기 ─────────────────────────

        private void Awake() => rig = new DressPreviewRig(preview);

        // UIDocument 는 켜질 때마다 화면 트리를 새로 만들므로 요소 연결도 여기서 한다.
        private void OnEnable()
        {
            BindElements();
            ApplyFont();
            SetOpen(false);
        }

        private void OnDisable()
        {
            if (IsOpen) Close();
        }

        private void LateUpdate()
        {
            if (!IsOpen) return;
            rig.Tick(Time.unscaledDeltaTime);

            bool canFinish = !busy && dress != null && dress.PendingCount == 0;
            if (canFinish != finishEnabled)
            {
                finishEnabled = canFinish;
                finishButton.SetEnabled(canFinish);
            }
        }

        private void OnDestroy()
        {
            if (IsOpen) Close();
            icons?.Dispose();
            icons = null;
            DestroyPatternTextures();
            DestroySavedPhotos();
        }

        // ───────────────────────── 공개 API ─────────────────────────

        /// <summary>화면을 연다. 지금 모습을 기억해 두었다가 돌아가기 때 되돌린다.</summary>
        public void Open(DressController controller, IAssetProvider assetProvider, DressCustomizeSetup data)
        {
            if (SetTarget(controller, assetProvider, data)) Open();
        }

        /// <summary>
        /// 열지 않고 대상만 정한다. 닫힌 상태에서 '옷 갈아입기' 버튼이나 <see cref="Open()"/> 으로 열 수 있게 된다.
        /// </summary>
        public bool SetTarget(DressController controller, IAssetProvider assetProvider, DressCustomizeSetup data)
        {
            if (controller == null || data == null || data.Catalog == null || data.TabLayout == null)
            {
                Debug.LogError("[DressCustomizeScreen] DressController, Catalog, TabLayout 이 모두 있어야 엽니다.", this);
                return false;
            }
            if (IsOpen) Close();

            if (provider != assetProvider)
            {
                icons?.Dispose();
                icons = null;
            }
            dress = controller;
            provider = assetProvider;
            setup = data;
            appearance = controller.GetComponent<AvatarAppearance>();
            if (icons == null && provider != null)
            {
                icons = new DressIconLoader(provider);
                icons.Loaded += (item, _) => grid.Refresh(item);
            }
            SetOpen(false);
            return true;
        }

        /// <summary>마지막으로 정한 아바타·데이터로 연다.</summary>
        public void Open()
        {
            if (IsOpen || dress == null || setup == null) return;
            if (CanOpen != null && !CanOpen()) return;

            snapshot = DressPresets.Capture(dress, appearance);
            snapshotJson = snapshot.ToJson();
            pending.Clear();
            failed.Clear();
            dress.SlotChanged += OnSlotChanged;

            rig.Begin(previewCamera != null ? previewCamera : Camera.main, dress.transform);

            bool canRandom = setup.RandomRules != null;
            randomOutfitButton.style.display = canRandom ? DisplayStyle.Flex : DisplayStyle.None;
            randomCharacterButton.style.display = canRandom ? DisplayStyle.Flex : DisplayStyle.None;
            SetStatus("");

            BuildGroups();
            IsOpen = true;
            SetOpen(true);
            SelectGroup(groups.Count > 0 ? groups[0] : null);
            Opened?.Invoke();
        }

        /// <summary>이벤트 없이 닫는다. 모습은 지금 그대로 둔다.</summary>
        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            if (dress != null) dress.SlotChanged -= OnSlotChanged;
            icons?.Clear();
            rig.End();
            pointers.Clear();
            SetBusy(false);
            confirmOverlay.EnableInClassList("dc-visible", false);
            SetOpen(false);
            Closed?.Invoke();
        }

        /// <summary>
        /// 뒤로 가기 입력(Esc 등)용. 확인창이 떠 있으면 확인창만 닫고,
        /// 아니면 '돌아가기'를 누른 것과 같다(바뀐 게 있으면 확인창을 띄운다).
        /// </summary>
        public void RequestReturn()
        {
            if (!IsOpen) return;
            if (confirmOverlay.ClassListContains("dc-visible"))
            {
                confirmOverlay.EnableInClassList("dc-visible", false);
                return;
            }
            OnReturnClicked();
        }

        // ───────────────────────── 화면 구성 ─────────────────────────

        private void BindElements()
        {
            var doc = GetComponent<UIDocument>();
            root = doc.rootVisualElement.Q("root") ?? doc.rootVisualElement;
            screen = root.Q("screen");
            preview_ = root.Q("preview-area");
            groupToggle = root.Q("group-toggle");
            tabsView = root.Q<ScrollView>("tabs");
            slotTitle = root.Q<Label>("slot-title");
            gridHost = root.Q("grid-host");
            optionsView = root.Q<ScrollView>("options");
            statusLabel = root.Q<Label>("status");
            busyOverlay = root.Q("busy");
            confirmOverlay = root.Q("confirm");
            returnButton = root.Q<Button>("return-button");
            finishButton = root.Q<Button>("finish-button");
            openButton = root.Q<Button>("open-button");
            randomOutfitButton = root.Q<Button>("random-outfit-button");
            randomCharacterButton = root.Q<Button>("random-character-button");

            grid = new DressItemGrid(gridHost, cellSize, minCellWidth, StateOf, IconOf, OnCellClicked);

            returnButton.clicked += OnReturnClicked;
            finishButton.clicked += OnFinishClicked;
            openButton.clicked += () => Open();
            randomOutfitButton.clicked += () => Randomize(withAppearance: false);
            randomCharacterButton.clicked += () => Randomize(withAppearance: true);
            root.Q<Button>("confirm-cancel").clicked += () => confirmOverlay.EnableInClassList("dc-visible", false);
            root.Q<Button>("confirm-discard").clicked += () => DiscardAndReturn().Forget();

            // 아이콘 + 짧은 글자. "버리고 돌아가기" 같은 확인 창 버튼은 글자 그대로 둔다.
            IconButtons.Decorate(returnButton, UiIconKind.Back);
            IconButtons.Decorate(finishButton, UiIconKind.Check);
            IconButtons.Decorate(openButton, UiIconKind.Hanger);
            IconButtons.Decorate(randomOutfitButton, UiIconKind.Dice);
            IconButtons.Decorate(randomCharacterButton, UiIconKind.Sparkle);

            preview_.RegisterCallback<PointerDownEvent>(OnPointerDown);
            preview_.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            preview_.RegisterCallback<PointerUpEvent>(e => ReleasePointer(e.pointerId));
            preview_.RegisterCallback<PointerCancelEvent>(e => ReleasePointer(e.pointerId));
            preview_.RegisterCallback<PointerCaptureOutEvent>(e => pointers.Remove(e.pointerId));
            preview_.RegisterCallback<WheelEvent>(e =>
            {
                if (Mathf.Abs(e.delta.y) > 0.001f) rig.Zoom(-Mathf.Sign(e.delta.y) * 0.08f);
                e.StopPropagation();
            });
        }

        private void ApplyFont()
        {
            var fa = font != null ? font : GetOsFont(osFontFamilies);
            if (fa != null) root.style.unityFontDefinition = FontDefinition.FromSDFFont(fa);
        }

        private static FontAsset GetOsFont(string[] families)
        {
            if (osFont != null) return osFont;
            if (families == null) return null;
            foreach (var family in families)
            {
                if (string.IsNullOrEmpty(family)) continue;
                var fa = FontAsset.CreateFontAsset(family, "Regular");
                if (fa == null) continue;
                fa.hideFlags = HideFlags.DontSave;
                return osFont = fa;
            }
            Debug.LogWarning("[DressCustomizeScreen] 한글 글꼴을 찾지 못했습니다. Font 칸에 한글 폰트 에셋을 넣어 주세요.");
            return null;
        }

        private void SetOpen(bool open)
        {
            screen.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            bool showOpen = !open && showOpenButtonWhenClosed && dress != null;
            openButton.style.display = showOpen ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private void BuildGroups()
        {
            groups.Clear();
            groupToggle.Clear();
            foreach (var g in setup.TabLayout.Groups)
            {
                if (g == null) continue;
                var group = new GroupEntry { Name = g.Name, IconKind = IconButtons.Parse(g.IconId, UiIconKind.Shirt) };
                foreach (var t in g.Tabs)
                {
                    if (t?.Slot == null) continue;
                    group.Tabs.Add(new TabEntry { Kind = TabKind.Slot, Slot = t.Slot, Icon = t.Icon, IconKind = IconButtons.Parse(t.IconId, UiIconKind.Shirt), Name = t.Slot.DisplayName });
                }
                if (group.Tabs.Count > 0) groups.Add(group);
            }

            bool hasBody = appearance != null && (appearance.Colors.Count > 0 || appearance.Scales.Count > 0);
            if (hasBody)
            {
                if (groups.Count == 0) groups.Add(new GroupEntry { Name = bodyTabName, IconKind = UiIconKind.Face });
                groups[^1].Tabs.Add(new TabEntry { Kind = TabKind.Body, IconKind = UiIconKind.Body, Name = bodyTabName });
            }

            if (setup.Outfits != null)
            {
                var outfitGroup = new GroupEntry { Name = outfitGroupName, IconKind = UiIconKind.Hanger };
                outfitGroup.Tabs.Add(new TabEntry { Kind = TabKind.Recommended, IconKind = UiIconKind.Star, Name = recommendedTabName });
                if (setup.OutfitStore != null) outfitGroup.Tabs.Add(new TabEntry { Kind = TabKind.Saved, IconKind = UiIconKind.Heart, Name = savedTabName });
                groups.Insert(0, outfitGroup); // 맨 앞: 화면을 열면 코디부터 보인다
            }

            foreach (var group in groups)
            {
                var g = group;
                g.Button = IconButtons.Create(g.IconKind, g.Name, () => SelectGroup(g));
                g.Button.AddToClassList("dc-group-button");
                groupToggle.Add(g.Button);
            }
            // 그룹이 하나뿐이면 토글은 필요 없다.
            groupToggle.style.visibility = groups.Count > 1 ? Visibility.Visible : Visibility.Hidden;
        }

        private void SelectGroup(GroupEntry group)
        {
            if (currentGroup != null && currentTab != null) currentGroup.LastTab = currentGroup.Tabs.IndexOf(currentTab);
            currentGroup = group;
            foreach (var g in groups) g.Button.EnableInClassList("dc-selected", g == group);

            tabsView.Clear();
            if (group == null)
            {
                SelectTab(null);
                return;
            }
            foreach (var tab in group.Tabs)
            {
                var t = tab;
                t.Button = IconButtons.Create(t.IconKind, t.Name, () => SelectTab(t), stacked: true);
                t.Button.AddToClassList("dc-tab");
                if (t.Icon != null)
                {
                    // 스프라이트 아이콘이 있으면 그린 아이콘 대신 쓴다.
                    var drawn = t.Button.Q(className: IconButtons.IconClass);
                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("dc-tab-icon");
                    icon.style.backgroundImage = new StyleBackground(t.Icon);
                    t.Button.Insert(drawn != null ? t.Button.IndexOf(drawn) : 0, icon);
                    drawn?.RemoveFromHierarchy();
                }
                tabsView.Add(t.Button);
            }
            SelectTab(group.Tabs[Mathf.Clamp(group.LastTab, 0, group.Tabs.Count - 1)]);
        }

        private void SelectTab(TabEntry tab)
        {
            currentTab = tab;
            if (currentGroup != null)
            {
                foreach (var t in currentGroup.Tabs) t.Button?.EnableInClassList("dc-selected", t == tab);
            }

            entries.Clear();
            iconItems.Clear();
            if (tab == null)
            {
                slotTitle.text = "";
                gridHost.style.display = DisplayStyle.None;
                icons?.Clear();
                optionsView.Clear();
                return;
            }

            slotTitle.text = tab.Name;
            if (tab.Kind != TabKind.Slot)
            {
                // 피부·체형·코디: 그리드 대신 옵션 영역만 크게 보여 준다.
                gridHost.style.display = DisplayStyle.None;
                optionsView.style.maxHeight = new StyleLength(StyleKeyword.None);
                optionsView.style.flexGrow = 1;
                optionsView.style.flexShrink = 1; // 내용이 길면 남은 높이에 맞춰 줄고 안에서 스크롤한다(아래 바를 덮지 않게)
                icons?.Clear();
                grid.SetItems(entries);
                BuildNonSlotOptions(tab);
                return;
            }

            gridHost.style.display = DisplayStyle.Flex;
            optionsView.style.maxHeight = StyleKeyword.Null;
            optionsView.style.flexGrow = StyleKeyword.Null;
            optionsView.style.flexShrink = StyleKeyword.Null;
            if (!tab.Slot.Required) entries.Add(null); // "없음". 모자·안경처럼 벗어도 빈 곳이 안 생기는 슬롯만
            setup.Catalog.GetItems(tab.Slot, iconItems);
            entries.AddRange(iconItems);
            grid.SetItems(entries);
            icons?.Show(iconItems);
            BuildSlotOptions();
        }

        // ───────────────────────── 그리드 ─────────────────────────

        private DressCellState StateOf(DressItemDefinition item)
        {
            var slot = currentTab?.Slot;
            if (slot == null) return DressCellState.Normal;
            bool hasPending = pending.TryGetValue(slot, out var waiting);
            if (item == null)
                return !hasPending && !dress.TryGetEquipped(slot, out _) ? DressCellState.Selected : DressCellState.Normal;
            if (hasPending && waiting == item) return DressCellState.Loading;
            if (failed.Contains(item)) return DressCellState.Failed;
            if (!hasPending && dress.TryGetEquipped(slot, out var eq) && eq.Definition == item) return DressCellState.Selected;
            return DressCellState.Normal;
        }

        private Sprite IconOf(DressItemDefinition item) => icons != null && icons.TryGet(item, out var s) ? s : null;

        private void OnCellClicked(DressItemDefinition item)
        {
            if (busy || currentTab?.Slot == null) return;
            var slot = currentTab.Slot;
            if (item == null)
            {
                if (slot.Required) return; // 비울 수 없는 슬롯에는 '없음' 칸을 만들지 않지만, 혹시 와도 벗기지 않는다
                pending.Remove(slot);
                dress.Unequip(slot);
                RefreshCurrent();
                return;
            }
            if (!pending.ContainsKey(slot) && dress.TryGetEquipped(slot, out var eq) && eq.Definition == item) return;
            EquipAsync(slot, item).Forget();
        }

        private async UniTaskVoid EquipAsync(SlotDefinition slot, DressItemDefinition item)
        {
            failed.Remove(item);
            pending[slot] = item;
            SetStatus("");
            RefreshCurrent();

            var result = await dress.EquipAsync(item, destroyCancellationToken);
            if (pending.TryGetValue(slot, out var waiting) && waiting == item) pending.Remove(slot);
            if (result == EquipResult.LoadFailed)
            {
                failed.Add(item);
                SetStatus($"'{DressItemGrid.ShortName(item)}'을(를) 불러오지 못했습니다");
            }
            if (IsOpen) RefreshCurrent();
        }

        private void OnSlotChanged(SlotDefinition slot, EquippedItem _)
        {
            rig.Refit(); // 큰 모자를 쓰면 화면 위로 잘리지 않게
            if (currentTab != null && currentTab.Slot == slot) RefreshCurrent();
        }

        private void RefreshCurrent()
        {
            if (!IsOpen || currentTab == null) return;
            if (currentTab.Kind != TabKind.Slot)
            {
                BuildNonSlotOptions(currentTab);
                return;
            }
            grid.RefreshAll();
            BuildSlotOptions();
        }

        // ───────────────────────── 색·외형 옵션 ─────────────────────────

        private void BuildSlotOptions()
        {
            optionsView.Clear();
            var slot = currentTab.Slot;
            if (pending.ContainsKey(slot))
            {
                AddHint("불러오는 중…");
                return;
            }
            if (!dress.TryGetEquipped(slot, out var eq))
            {
                AddHint("아이템을 고르면 색을 바꿀 수 있어요");
                return;
            }
            var channels = eq.Definition.ColorChannels;
            if (channels == null || channels.Count == 0)
            {
                AddHint("이 아이템은 색을 바꿀 수 없어요");
                return;
            }

            var palette = setup.Palette != null && setup.Palette.ItemColors.Count > 0
                ? setup.Palette.ItemColors
                : DressFallbackPalette.ItemColors;
            for (int ch = 0; ch < channels.Count && ch < DressColors.MaxChannels; ch++)
            {
                int channel = ch;
                var def = channels[ch];
                dress.TryGetColor(slot, channel, out var current);
                AddColorRow(string.IsNullOrEmpty(def?.Name) ? $"색 {ch + 1}" : def.Name, palette, current,
                    c => dress.SetColor(slot, channel, c),
                    def != null ? def.DefaultColor : Color.white);
            }

            if (eq.Definition.SupportsPattern) AddPatternRows(slot, palette);
        }

        private void BuildNonSlotOptions(TabEntry tab)
        {
            switch (tab.Kind)
            {
                case TabKind.Body: BuildBodyOptions(); break;
                case TabKind.Recommended: BuildRecommendedOutfits(); break;
                case TabKind.Saved: BuildSavedOutfits(); break;
            }
        }

        // ───────────────────────── 무늬 ─────────────────────────

        private const int PatternTextureSize = 64;
        private readonly Dictionary<DressPattern, Texture2D> patternTextures = new();

        /// <summary>무늬 미리보기: 흰색 + 알파 = 덮임. 배경색(옷 색) 위에 틴트(무늬 색)로 그린다.</summary>
        private Texture2D PatternTexture(DressPattern pattern)
        {
            if (patternTextures.TryGetValue(pattern, out var tex) && tex != null) return tex;
            const int size = PatternTextureSize;
            const int samples = 3;
            // 미리보기 한 칸이 보여 줄 실제 크기(m). 무늬 밀도가 달라도 같은 넓이를 보여 줘서 크고 작음이 드러난다.
            const float meters = 0.32f;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float sum = 0f;
                for (int sy = 0; sy < samples; sy++)
                for (int sx = 0; sx < samples; sx++)
                {
                    var q = new Vector2((x + (sx + 0.5f) / samples) / size, (y + (sy + 0.5f) / samples) / size) * meters;
                    sum += DressPatterns.Coverage(pattern, q);
                }
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(sum / (samples * samples) * 255f));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            patternTextures[pattern] = tex;
            return tex;
        }

        private void DestroyPatternTextures()
        {
            foreach (var tex in patternTextures.Values)
            {
                if (tex != null) Destroy(tex);
            }
            patternTextures.Clear();
        }

        /// <summary>옷 색 위에 무늬를 그린 작은 견본. pattern 이 null 이면 옷 색만.</summary>
        private VisualElement PatternSwatch(DressPattern pattern, Color baseColor, Color patternColor, string className)
        {
            var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.AddToClassList(className);
            swatch.style.backgroundColor = baseColor;
            if (pattern != null)
            {
                swatch.style.backgroundImage = new StyleBackground(PatternTexture(pattern));
                swatch.style.unityBackgroundImageTintColor = patternColor;
            }
            return swatch;
        }

        private void AddPatternRows(SlotDefinition slot, IReadOnlyList<Color> palette)
        {
            dress.TryGetColor(slot, 0, out var baseColor);
            dress.TryGetPattern(slot, out var current, out var patternColor);

            var row = NewRow("무늬");
            var tiles = new VisualElement();
            tiles.AddToClassList("dc-swatches");
            AddPatternTile(tiles, null, "없음", current == null, baseColor, patternColor, slot);
            foreach (var p in DressPatterns.All)
                AddPatternTile(tiles, p, p.DisplayName, p == current, baseColor, patternColor, slot);
            row.Add(tiles);
            optionsView.Add(row);

            if (current == null) return;
            var pattern = current;
            AddColorRow("무늬 색", palette, patternColor,
                c => dress.SetPattern(slot, pattern, c),
                DressPatterns.DefaultColor);
        }

        private void AddPatternTile(VisualElement parent, DressPattern pattern, string label, bool selected,
            Color baseColor, Color patternColor, SlotDefinition slot)
        {
            var tile = new VisualElement();
            tile.AddToClassList("dc-pattern-tile");
            tile.EnableInClassList("dc-selected", selected);
            tile.Add(PatternSwatch(pattern, baseColor, patternColor, "dc-pattern-swatch"));
            var name = new Label(label) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("dc-pattern-name");
            tile.Add(name);
            tile.RegisterCallback<ClickEvent>(_ =>
            {
                if (busy) return;
                // 무늬를 처음 고르면 옷 색과 겹치지 않는 색에서 시작하고, 무늬만 바꿀 땐 색을 유지한다.
                dress.TryGetPattern(slot, out var had, out var hadColor);
                dress.SetPattern(slot, pattern, had != null ? hadColor : ContrastColor(baseColor));
                RefreshCurrent();
            });
            parent.Add(tile);
        }

        /// <summary>밝은 옷엔 진한 남색, 어두운 옷엔 흰색.</summary>
        private static Color ContrastColor(Color baseColor)
        {
            float lum = 0.2126f * baseColor.r + 0.7152f * baseColor.g + 0.0722f * baseColor.b;
            return lum > 0.55f ? new Color32(0x2B, 0x3F, 0x7A, 0xFF) : Color.white;
        }

        // ───────────────────────── 코디 ─────────────────────────

        private IReadOnlyCollection<SlotDefinition> OutfitSlots
        {
            get
            {
                var list = new List<SlotDefinition>();
                foreach (var s in setup.Outfits.OutfitSlots)
                {
                    if (s != null) list.Add(s);
                }
                return list;
            }
        }

        private void BuildRecommendedOutfits()
        {
            optionsView.Clear();
            var outfits = setup.Outfits.Outfits;
            if (outfits.Count == 0)
            {
                AddHint("추천 코디가 없어요");
                return;
            }
            AddHint("카드를 누르면 머리·얼굴은 그대로 두고 옷만 바꿔 입어요");
            foreach (var outfit in outfits)
            {
                if (outfit?.Preset == null) continue;
                var o = outfit;
                var card = OutfitCard(o.Name, o.Description, o.Preset, o.Photo);
                card.AddToClassList("dc-clickable");
                card.RegisterCallback<ClickEvent>(_ => WearOutfit(o.Preset, o.Name));
                optionsView.Add(card);
            }
        }

        private void BuildSavedOutfits()
        {
            optionsView.Clear();
            var store = setup.OutfitStore;
            AddHint("지금 입은 옷(머리·얼굴 빼고)을 칸에 저장해 두고 언제든 다시 입을 수 있어요");
            for (int i = 0; i < store.Capacity; i++)
            {
                int index = i;
                string defaultName = $"{savedTabName} {i + 1}";
                bool used = store.TryGet(i, out var name, out var preset);
                var card = used
                    ? OutfitCard(string.IsNullOrEmpty(name) ? defaultName : name, null, preset, SavedPhoto(index))
                    : OutfitCard(defaultName, "빈 칸", null, null);

                var buttons = new VisualElement();
                buttons.AddToClassList("dc-outfit-buttons");
                if (used) buttons.Add(SmallButton(UiIconKind.Hanger, "입기", () => WearOutfit(preset, defaultName), primary: true));
                buttons.Add(SmallButton(UiIconKind.Save, used ? "덮어쓰기" : "저장", () =>
                {
                    var current = DressOutfits.Extract(DressPresets.Capture(dress), OutfitSlots, setup.Catalog);
                    bool saved = store.Set(index, defaultName, current);
                    if (saved && store is IDressOutfitPhotoStore photos)
                    {
                        var png = DressOutfitPhoto.Capture(dress.transform, photoLayer);
                        if (png != null) photos.SetPhoto(index, png);
                    }
                    ForgetSavedPhoto(index);
                    SetStatus(saved ? $"{defaultName}에 저장했어요" : "저장하지 못했습니다");
                    RefreshCurrent();
                }));
                if (used) buttons.Add(SmallButton(UiIconKind.Trash, "지우기", () =>
                {
                    store.Clear(index);
                    ForgetSavedPhoto(index);
                    SetStatus("");
                    RefreshCurrent();
                }));
                // 사진 옆 한 줄에 버튼까지 넣으면 칩이 찌그러져서, 버튼은 정보 아래 줄에 둔다.
                (card.Q(className: "dc-outfit-info") ?? card).Add(buttons);
                optionsView.Add(card);
            }
        }

        private Button SmallButton(UiIconKind icon, string text, Action onClick, bool primary = false)
        {
            var button = IconButtons.Create(icon, text, () =>
            {
                if (!busy) onClick();
            });
            button.AddToClassList("dc-button");
            button.AddToClassList("dc-small-button");
            if (primary) button.AddToClassList("dc-primary");
            return button;
        }

        // "내 코디" 사진은 칸마다 한 번 읽어 둔다. 저장·지우기 때 버리고, 화면이 없어질 때 파괴한다.
        private readonly Dictionary<int, Texture2D> savedPhotos = new();

        private Texture2D SavedPhoto(int index)
        {
            if (savedPhotos.TryGetValue(index, out var cached)) return cached;
            Texture2D texture = null;
            var bytes = (setup?.OutfitStore as IDressOutfitPhotoStore)?.GetPhoto(index);
            if (bytes != null)
            {
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                if (!texture.LoadImage(bytes))
                {
                    Destroy(texture);
                    texture = null;
                }
            }
            savedPhotos[index] = texture;
            return texture;
        }

        private void ForgetSavedPhoto(int index)
        {
            if (savedPhotos.TryGetValue(index, out var texture) && texture != null) Destroy(texture);
            savedPhotos.Remove(index);
        }

        private void DestroySavedPhotos()
        {
            foreach (var texture in savedPhotos.Values)
            {
                if (texture != null) Destroy(texture);
            }
            savedPhotos.Clear();
        }

        /// <summary>입은 모습 사진 + 이름·설명 + 아이템별 색 견본과 이름. preset 이 null 이면 빈 칸.</summary>
        private VisualElement OutfitCard(string title, string description, DressPreset preset, Texture2D photo)
        {
            var card = new VisualElement();
            card.AddToClassList("dc-outfit-card");

            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.AddToClassList("dc-outfit-photo");
            if (photo != null) frame.style.backgroundImage = new StyleBackground(photo);
            card.Add(frame);

            var info = new VisualElement();
            info.AddToClassList("dc-outfit-info");
            var titleLabel = new Label(title);
            titleLabel.AddToClassList("dc-outfit-title");
            info.Add(titleLabel);
            if (!string.IsNullOrEmpty(description))
            {
                var desc = new Label(description);
                desc.AddToClassList("dc-outfit-desc");
                info.Add(desc);
            }

            if (preset != null)
            {
                var pieces = new VisualElement();
                pieces.AddToClassList("dc-outfit-pieces");
                // 저장된 순서(아이템 id 순)가 아니라 코디 슬롯 순서(상의 → 하의 → 신발 …)로 보여 준다.
                var order = setup.Outfits != null ? setup.Outfits.OutfitSlots : null;
                var ordered = new List<(int rank, DressItemDefinition def, DressPreset.Item item)>();
                foreach (var item in preset.items)
                {
                    var def = item != null ? setup.Catalog.Find(item.itemId) : null;
                    if (def == null) continue;
                    int rank = -1;
                    if (order != null)
                    {
                        for (int i = 0; i < order.Count; i++)
                        {
                            if (order[i] == def.Slot) { rank = i; break; }
                        }
                    }
                    ordered.Add((rank < 0 ? int.MaxValue : rank, def, item));
                }
                ordered.Sort((a, b) => a.rank.CompareTo(b.rank));

                foreach (var (_, def, item) in ordered)
                {
                    var piece = new VisualElement();
                    piece.AddToClassList("dc-outfit-piece");
                    var baseColor = def.ColorChannels.Count > 0 ? def.ColorChannels[0].DefaultColor : Color.gray;
                    if (item.colors is { Count: > 0 }) DressPreset.TryParseHex(item.colors[0], out baseColor);
                    var pattern = DressPatterns.Find(item.pattern);
                    var patternColor = DressPatterns.DefaultColor;
                    if (pattern != null && !string.IsNullOrEmpty(item.patternColor)) DressPreset.TryParseHex(item.patternColor, out patternColor);
                    piece.Add(PatternSwatch(pattern, baseColor, patternColor, "dc-outfit-chip"));
                    // 아이템에는 보이는 이름이 없어(id 는 영어) 슬롯 이름(상의·모자 …)을 붙인다. 생김새는 칩의 색·무늬로 보인다.
                    var label = def.Slot != null ? def.Slot.DisplayName : DressItemGrid.ShortName(def);
                    var name = new Label(label) { pickingMode = PickingMode.Ignore };
                    name.AddToClassList("dc-outfit-piece-name");
                    piece.Add(name);
                    pieces.Add(piece);
                }
                info.Add(pieces);
            }
            card.Add(info);
            return card;
        }

        private void WearOutfit(DressPreset outfit, string label)
        {
            if (busy || outfit == null) return;
            var merged = DressOutfits.Merge(DressPresets.Capture(dress), outfit, OutfitSlots, setup.Catalog);
            ApplyPresetAsync(merged, withAppearance: false, label).Forget();
        }

        private void BuildBodyOptions()
        {
            optionsView.Clear();
            if (appearance == null) return;

            var skins = setup.Palette != null && setup.Palette.SkinColors.Count > 0
                ? setup.Palette.SkinColors
                : DressFallbackPalette.SkinColors;
            foreach (var p in appearance.Colors)
            {
                var param = p;
                appearance.TryGetColor(param.Id, out var current);
                AddColorRow(string.IsNullOrEmpty(param.Name) ? param.Id : param.Name, skins, current,
                    c => appearance.SetColor(param.Id, c), param.DefaultColor);
            }

            foreach (var p in appearance.Scales)
            {
                var param = p;
                appearance.TryGetValue(param.Id, out var value);
                var row = NewRow(string.IsNullOrEmpty(param.Name) ? param.Id : param.Name);
                var slider = new Slider(0f, 1f) { value = value };
                slider.RegisterValueChangedCallback(e => appearance.SetValue(param.Id, e.newValue));
                row.Add(slider);
                var reset = new Button(() =>
                {
                    appearance.SetValue(param.Id, param.DefaultValue);
                    slider.SetValueWithoutNotify(param.DefaultValue);
                });
                IconButtons.Decorate(reset, UiIconKind.Undo, "기본");
                reset.AddToClassList("dc-button");
                reset.AddToClassList("dc-small-button");
                row.Add(reset);
                optionsView.Add(row);
            }

            var resetAll = new Button(() =>
            {
                appearance.ResetAll();
                BuildBodyOptions();
            });
            IconButtons.Decorate(resetAll, UiIconKind.Undo, "외형 모두 기본으로");
            resetAll.AddToClassList("dc-button");
            resetAll.style.alignSelf = Align.FlexStart;
            resetAll.style.marginTop = 12;
            optionsView.Add(resetAll);
        }

        private void AddColorRow(string label, IReadOnlyList<Color> palette, Color current, Action<Color> set, Color defaultColor)
        {
            var row = NewRow(label);
            var swatches = new VisualElement();
            swatches.AddToClassList("dc-swatches");
            string currentHex = ColorUtility.ToHtmlStringRGB(current);
            foreach (var color in palette)
            {
                var c = color;
                var swatch = new VisualElement();
                swatch.AddToClassList("dc-swatch");
                swatch.style.backgroundColor = c;
                swatch.EnableInClassList("dc-selected", ColorUtility.ToHtmlStringRGB(c) == currentHex);
                swatch.RegisterCallback<ClickEvent>(_ =>
                {
                    if (busy) return;
                    set(c);
                    RefreshCurrent();
                });
                swatches.Add(swatch);
            }
            row.Add(swatches);

            var reset = new Button(() =>
            {
                if (busy) return;
                set(defaultColor);
                RefreshCurrent();
            });
            IconButtons.Decorate(reset, UiIconKind.Undo, "기본");
            reset.AddToClassList("dc-button");
            reset.AddToClassList("dc-small-button");
            row.Add(reset);
            optionsView.Add(row);
        }

        private VisualElement NewRow(string label)
        {
            var row = new VisualElement();
            row.AddToClassList("dc-option-row");
            var l = new Label(label);
            l.AddToClassList("dc-option-label");
            row.Add(l);
            return row;
        }

        private void AddHint(string text)
        {
            var hint = new Label(text);
            hint.AddToClassList("dc-options-hint");
            optionsView.Add(hint);
        }

        // ───────────────────────── 랜덤 · 완료 · 돌아가기 ─────────────────────────

        private void Randomize(bool withAppearance)
        {
            if (busy || setup.RandomRules == null) return;
            var preset = DressRandomizer.CreateOutfit(setup.Catalog, setup.RandomRules, setup.Palette, rng);
            if (withAppearance) DressRandomizer.AddRandomAppearance(preset, appearance, setup.RandomRules, setup.Palette, rng);
            ApplyPresetAsync(preset, withAppearance, withAppearance ? "랜덤 캐릭터" : "랜덤 코디").Forget();
        }

        private async UniTask<bool> ApplyPresetAsync(DressPreset preset, bool withAppearance, string label)
        {
            SetBusy(true);
            pending.Clear();
            failed.Clear();
            PresetApplyResult result;
            try
            {
                result = await DressPresets.ApplyAsync(preset, setup.Catalog, dress, withAppearance ? appearance : null,
                    destroyCancellationToken);
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            finally
            {
                SetBusy(false);
            }
            SetStatus(result.Failed > 0 || result.MissingItemIds.Count > 0
                ? $"{label}: {result.Failed + result.MissingItemIds.Count}개를 입히지 못했습니다"
                : "");
            RefreshCurrent();
            return true;
        }

        private void OnFinishClicked()
        {
            if (busy || dress.PendingCount > 0) return;
            var preset = DressPresets.Capture(dress, appearance);
            Close();
            Finished?.Invoke(preset);
        }

        private void OnReturnClicked()
        {
            if (busy) return;
            bool changed = dress.PendingCount > 0 || DressPresets.Capture(dress, appearance).ToJson() != snapshotJson;
            if (!changed)
            {
                Close();
                Returned?.Invoke();
                return;
            }
            confirmOverlay.EnableInClassList("dc-visible", true);
        }

        private async UniTaskVoid DiscardAndReturn()
        {
            confirmOverlay.EnableInClassList("dc-visible", false);
            if (!await ApplyPresetAsync(snapshot, withAppearance: true, "되돌리기")) return;
            Close();
            Returned?.Invoke();
        }

        private void SetBusy(bool value)
        {
            busy = value;
            busyOverlay.EnableInClassList("dc-visible", value);
        }

        private void SetStatus(string text) => statusLabel.text = text;

        // ───────────────────────── 미리보기 입력 ─────────────────────────

        private void OnPointerDown(PointerDownEvent e)
        {
            if (!IsOpen) return;
            pointers[e.pointerId] = e.position;
            preview_.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (!pointers.TryGetValue(e.pointerId, out var last)) return;
            Vector2 now = e.position;

            if (pointers.Count == 1)
            {
                rig.Rotate(now.x - last.x);
            }
            else if (pointers.Count == 2)
            {
                // 핀치: 두 손가락 거리 변화 비율만큼 확대.
                Vector2 other = default;
                foreach (var kv in pointers)
                {
                    if (kv.Key != e.pointerId) other = kv.Value;
                }
                float before = Vector2.Distance(last, other);
                float after = Vector2.Distance(now, other);
                if (before > 1f) rig.Zoom((after - before) / before);
            }
            pointers[e.pointerId] = now;
        }

        private void ReleasePointer(int pointerId)
        {
            pointers.Remove(pointerId);
            if (preview_.HasPointerCapture(pointerId)) preview_.ReleasePointer(pointerId);
        }
    }

    /// <summary>팔레트 에셋이 없을 때 쓰는 기본 색.</summary>
    internal static class DressFallbackPalette
    {
        public static readonly Color[] ItemColors =
        {
            new Color32(0xF4, 0xF4, 0xF4, 0xFF), new Color32(0x8C, 0x8C, 0x8C, 0xFF), new Color32(0x2A, 0x2A, 0x2E, 0xFF),
            new Color32(0x6B, 0x4A, 0x2E, 0xFF), new Color32(0xE3, 0xCD, 0xA4, 0xFF), new Color32(0xD9, 0x41, 0x41, 0xFF),
            new Color32(0xF0, 0x8C, 0x3C, 0xFF), new Color32(0xF2, 0xD2, 0x4B, 0xFF), new Color32(0x5B, 0xB5, 0x5B, 0xFF),
            new Color32(0x6C, 0xCF, 0xC0, 0xFF), new Color32(0x5A, 0xA9, 0xE6, 0xFF), new Color32(0x2B, 0x3F, 0x7A, 0xFF),
            new Color32(0x8E, 0x62, 0xC9, 0xFF), new Color32(0xEF, 0xA3, 0xC8, 0xFF),
        };

        public static readonly Color[] SkinColors =
        {
            new Color32(0xFF, 0xEC, 0xE2, 0xFF), new Color32(0xFF, 0xE0, 0xD2, 0xFF), new Color32(0xF5, 0xD0, 0xB5, 0xFF),
            new Color32(0xE8, 0xBE, 0x9C, 0xFF), new Color32(0xD6, 0xA4, 0x80, 0xFF), new Color32(0xB9, 0x84, 0x60, 0xFF),
            new Color32(0x96, 0x66, 0x48, 0xFF), new Color32(0x6E, 0x4A, 0x35, 0xFF),
        };
    }
}
