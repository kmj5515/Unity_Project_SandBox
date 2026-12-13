# Unity3D_SandBox

Unity 6 샌드박스. 쿼터뷰 마을을 걸어 다니며 옷을 갈아입고, 장소·날씨에 따라 소리가 바뀌는 작은 데모 위에서
기반 시스템(에셋 로더, 맵 저작 도구, Wwise 사운드, UI 스택, 성능 HUD)을 설계·검증한다.

| 시스템 | 위치 | 문서 |
|---|---|---|
| AssetLoader — Addressables 공유·지연 해제 로더 | `SandBox/Assets/AssetLoader` | [docs/asset-loader.md](docs/asset-loader.md) |
| MapTool — 격자 기반 맵 저작 도구 | UPM `com.kmj5515.maptool` v1.2.0 | [docs/maptool.md](docs/maptool.md) |
| Audio — Wwise 사운드 서비스, 존·발소리·볼륨·날씨 | UPM `com.kmj5515.audio(.wwise)` v1.2.0 | [docs/audio-wwise.md](docs/audio-wwise.md) |
| UI Stack — 레이어 스택, 입력 포커스·뒤로가기·일시정지를 한곳에서 결정 | UPM `com.kmj5515.uistack` v1.0.0 | [docs/ui-stack-design.md](docs/ui-stack-design.md) |
| PerfHud — 게임 안 성능 HUD(F9), 규칙 진단, AI 조언(선택) | `SandBox/Assets/PerfHud` | [docs/perf-hud.md](docs/perf-hud.md) |
| 설계 판단과 성과 정리 | — | [docs/portfolio.md](docs/portfolio.md) |

## 요구 사항

- Unity **6000.3.30f1** (URP, Input System, UI Toolkit)
- **git이 PATH에 있어야 한다** — UniTask·MapTool·Audio·UI Stack·Wwise Addressables를 git URL로 받는다
- Wwise 2026.1.5는 **소리를 고칠 때만** 필요하다. 생성된 뱅크(`Assets/WwiseData`)가 커밋되어 있어 Wwise 없이도 소리가 난다

## 데모 실행

마을 데모는 라이선스 에셋으로 만들어서 저장소에 없다(gitignore). 에셋이 있으면 직접 만든다.

1. 에셋 스토어에서 받아 임포트
   - OccaSoftware *Low Poly Fantasy Village* → `Assets/OccaSoftware/Low Poly Fantasy Village`
   - Cookii Studio *3D Low-Poly Modular Chibi Everyday Citizens* → `Assets/Cookii Studio/…`
2. `Tools/AvatarDress/Chibi 콘텐츠 생성` → 캐릭터·옷 Addressables 콘텐츠
3. `Tools/Demo/마을 데모 맵 생성` → `Assets/LocalContent/Village/Demo/VillageDemo.unity`가 열린다
4. `Assets/Scenes/Title.unity`(타이틀)에서 플레이. 마을 씬을 바로 플레이해도 된다(새 게임과 같다)

타이틀: 이어하기(가장 최근 저장) / 새 게임 / 불러오기 / 설정 / 종료. 설정(타이틀·일시정지 공통)은 볼륨 3종과 해상도·창 모드·수직 동기화·그래픽 품질.
저장은 자동 저장 1칸 + 수동 3칸(`persistentDataPath/saves/*.json`)이고 플레이 시간, 옷차림, 날씨·계절·시각, 플레이어 위치·방향을 담는다.
일시정지 메뉴 '저장'으로 수동 저장하고, 5분마다·게임 종료 때·'타이틀로' 갈 때 자동 저장한다.
타이틀 씬은 `Tools/Demo/타이틀 씬 만들기`로 다시 만들 수 있다(빌드 설정 맨 앞에 둔다).
집 세 채는 문 앞에서 E로 드나든다. 카메라가 문 쪽으로 다가가며 화면이 검게 덮였다 걷히고, 실내(같은 씬의 마을 아래 방)로 옮겨진다.
실내는 천장이 없고 카메라 쪽 벽이 낮아진다. 이미 만든 씬에는 `Tools/Demo/마을 데모 집(문·실내) 배치`로 넣는다. 집을 문이 길 쪽을 보게 돌려 놓고 실내를 새로 만든다.

| 동작 | 키보드·마우스 | 패드 |
|---|---|---|
| 이동 | WASD / 방향키 | 왼쪽 스틱 |
| 카메라 회전 | Q / E (문 앞에서는 E가 문) | LB / RB |
| 집 문 드나들기 | E | X |
| 줌 | 휠 | 오른쪽 스틱 위아래 |
| 옷 갈아입기 | C | Y |
| 일시정지 메뉴 (저장, 설정, 타이틀로, 종료) | Esc | Start (닫기·돌아가기 B) |
| 메뉴 이동 / 결정 | 방향키·마우스 / Enter·클릭 | 왼쪽 스틱·십자키 / A |
| 디버그: 로더 통계 / 날씨 관리자 | F1 / F2 (개발 빌드만) | — |
| 성능 HUD: 꺼짐 → 한 줄 → 전체 / 탭 넘기기 | F9 / Shift+F9 (에디터·개발 빌드만) | — |

## 테스트

`Window > General > Test Runner` → EditMode 681개(엔진 없이 몇 초), PlayMode 44개(UI Stack 20, 성능 HUD 9, 데모 10, 실제 Wwise 엔진 5).
패키지 테스트도 `testables`에 등록해 두어 함께 돈다.
명령줄: `Unity -batchmode -nographics -projectPath SandBox -runTests -testPlatform EditMode -testResults results.xml`
PlayMode를 명령줄로 돌릴 때는 `-nographics`를 빼고 `-wwiseEnableWithNoGraphics`를 붙인다(없으면 batchmode에서 Wwise가 초기화되지 않아 Wwise 엔진 테스트 5개가 시간 초과).

빌드 전에는 검증 게이트 세 개가 돈다 — Wwise 이름, 프로젝트 이름(날씨·일시정지·메뉴 소리), 맵. 오류가 있으면 빌드가 멈춘다.

## 음원

모두 CC0, 메뉴 효과음은 합성 톤. 출처와 변환 내역은 `SandBox/HelloWorld_WwiseProject/Originals/SFX/CREDITS.txt`.
