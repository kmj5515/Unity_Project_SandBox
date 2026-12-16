# Unity3D_SandBox

Unity 6 샌드박스. 쿼터뷰 마을을 최대 4명이 같이 걸어 다니며 옷을 갈아입고 마을 사람과 이야기하고, 장소·날씨에 따라 소리가 바뀌는 작은 데모 위에서
기반 시스템(에셋 로더, 맵 저작 도구, Wwise 사운드, UI 스택, 성능 HUD, 같이 하기 네트워크)을 설계·검증한다.

**다운로드 (Windows 64비트):** [SandBox_v1.0.0.zip](https://drive.google.com/file/d/1zom3HB_DupVv8oHwekiU8-r_CY-1HXVC/view?usp=drive_link) — 압축을 풀고 `SandBox.exe` 실행

![4명이 같이 하는 마을 — 호스트가 켠 비가 모든 창에 내린다](docs/images/coop-rain.jpg)

| 옷 갈아입기 | 날씨 관리자 (F2, 혼자·방장만) | 집 안 — 비가 멈추고 밖에서는 안 보인다 |
|---|---|---|
| ![옷장](docs/images/wardrobe.jpg) | ![날씨 관리자](docs/images/weather-admin.jpg) | ![집 안](docs/images/coop-house.jpg) |

| 시스템 | 위치 | 문서 |
|---|---|---|
| AssetLoader — Addressables 공유·지연 해제 로더 | `SandBox/Assets/AssetLoader` | [docs/asset-loader.md](docs/asset-loader.md) |
| MapTool — 격자 기반 맵 저작 도구 | UPM `com.kmj5515.maptool` v1.2.0 | [docs/maptool.md](docs/maptool.md) |
| Audio — Wwise 사운드 서비스, 존·발소리·볼륨·날씨 | UPM `com.kmj5515.audio(.wwise)` v1.3.1 | [docs/audio-wwise.md](docs/audio-wwise.md) |
| UI Stack — 레이어 스택, 입력 포커스·뒤로가기·일시정지를 한곳에서 결정 | UPM `com.kmj5515.uistack` v1.0.0 | [docs/ui-stack-design.md](docs/ui-stack-design.md) |
| PerfHud — 게임 안 성능 HUD(F9), 규칙 진단, AI 조언(선택) | `SandBox/Assets/PerfHud` | [docs/perf-hud.md](docs/perf-hud.md) |
| 같이 하기 — Netcode for GameObjects 최대 4명, 이동은 각자·세계는 호스트 기준 | `SandBox/Assets/Demo/Net` | [docs/coop-netcode.md](docs/coop-netcode.md) |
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

타이틀: 이어하기(가장 최근 저장) / 새 게임 / 불러오기 / 같이 하기 / 종료, 오른쪽 아래 아이콘으로 설정·크레딧. 설정(타이틀·일시정지 공통)은 볼륨 4종(전체·음악·환경음·효과음)과 해상도·창 모드·수직 동기화·그래픽 품질.
저장은 자동 저장 1칸 + 수동 3칸(`persistentDataPath/saves/*.json`, Windows는 `%USERPROFILE%/AppData/LocalLow/kmj5515/SandBox/saves`)이고 플레이 시간, 옷차림, 날씨·계절·시각, 플레이어 위치·방향을 담는다.
일시정지 메뉴 '저장'으로 수동 저장하고, 5분마다·게임 종료 때·'타이틀로' 갈 때 자동 저장한다.
타이틀 씬은 `Tools/Demo/타이틀 씬 만들기`로 다시 만들 수 있다(빌드 설정 맨 앞에 둔다).
집 세 채는 문 앞에서 F로 드나든다. 카메라가 문 쪽으로 다가가며 화면이 검게 덮였다 걷히고, 실내(같은 씬의 마을 아래 방)로 옮겨진다.
실내는 천장이 없고 카메라 쪽 벽이 낮아진다. 이미 만든 씬에는 `Tools/Demo/마을 데모 집(문·실내) 배치`로 넣는다. 집을 문이 길 쪽을 보게 돌려 놓고 실내를 새로 만든다.

마을 사람 다섯(순덕 할머니, 덕배 아저씨, 옷 만드는 로즈, 헤드폰 쓴 준, 돌아다니는 콩이)과 목장지기 뭉게에게 F로 말을 건다.
대사는 한 글자씩 사람마다 다른 높이의 목소리로 나오고, 비·눈이 오면 날씨 이야기를 먼저 한다. 로즈는 대화 끝에 옷장을 열어 준다.
목장의 양 5마리와 염소 1마리는 풀을 뜯고 돌아다니다 사람이 다가가면 도망가고, 6~15초마다 운다(염소는 4반음 높게).
씬을 넘어갈 때는 마을 그림 한 장과 팁 한 줄이 깔린 로딩 화면이 나온다.

**같이 하기**: 타이틀 '같이 하기'에서 방을 열거나 주소(기본 127.0.0.1:7777)로 참가한다. 최대 4명이고, 날씨·NPC·동물은 호스트를 따르며 저장은 호스트만 한다.
에디터에서는 `Tools/Demo/같이 하기 자동 시작 (에디터)`를 켜고 Multiplayer Play Mode 플레이어를 켠 채 Play하면 호스트가 열리고 클론이 바로 들어온다.
마을 에셋이 없으면 `Tools/Demo/같이 하기 시험 씬 만들기`의 CoopTest 씬으로 시험한다. 구조는 [docs/coop-netcode.md](docs/coop-netcode.md).

| 동작 | 키보드·마우스 | 패드 |
|---|---|---|
| 이동 | WASD / 방향키 | 왼쪽 스틱 |
| 카메라 회전 | Q / E | LB / RB |
| 집 문 드나들기 / 마을 사람과 이야기 | F | X |
| 줌 | 휠 | 오른쪽 스틱 위아래 |
| 옷 갈아입기 | C | Y |
| 일시정지 메뉴 (저장, 설정, 타이틀로, 종료) | Esc | Start (닫기·돌아가기 B) |
| 메뉴 이동 / 결정 | 방향키·마우스 / Enter·클릭 | 왼쪽 스틱·십자키 / A |
| 날씨 관리자 (혼자·방장만, 왼쪽 아래 버튼) | F2 | — |
| 디버그: 로더 통계 | F1 (개발 빌드만) | — |
| 성능 HUD: 꺼짐 → 한 줄 → 전체 / 탭 넘기기 | F9 / Shift+F9 (에디터·개발 빌드만) | — |

## 테스트

`Window > General > Test Runner` → EditMode 690개(엔진 없이 몇 초), PlayMode 50개(UI Stack 20, 데모 11, 성능 HUD 9, 실제 Wwise 엔진 6, 같이 하기 4).
패키지 테스트도 `testables`에 등록해 두어 함께 돈다.
명령줄: `Unity -batchmode -nographics -projectPath SandBox -runTests -testPlatform EditMode -testResults results.xml`
PlayMode를 명령줄로 돌릴 때는 `-nographics`를 빼고 `-wwiseEnableWithNoGraphics`를 붙인다(없으면 batchmode에서 Wwise가 초기화되지 않아 Wwise 엔진 테스트 5개가 시간 초과).

## 빌드

`Tools/Demo/릴리스 빌드` → `SandBox/Builds/Release/SandBox.exe`(F1·F9 디버그 키 없음), `Tools/Demo/같이 하기 시험 빌드` → `SandBox/Builds/CoopTest/SandBox.exe`(개발 빌드).
둘 다 Addressables를 먼저 빌드하고 빌드 설정의 씬 중 있는 것만 넣는다(마을 에셋이 없으면 타이틀·CoopTest만 들어가고 '새 게임'은 CoopTest로 간다).
릴리스 빌드에는 Wwise Release 엔진이 들어간다. 기본인 Profile 엔진은 프로파일러 연결 포트를 열어서 첫 실행 때 Windows 방화벽 창이 뜨기 때문이다. 시험 빌드와 에디터는 Profile 엔진을 그대로 쓴다.
빌드 전에는 검증 게이트 세 개가 돈다 — Wwise 이름, 프로젝트 이름(날씨·일시정지·메뉴 소리), 맵. 오류가 있으면 빌드가 멈춘다.

## 음원

효과음·환경음은 모두 CC0, 메뉴 효과음·NPC 목소리·배경음악 2곡은 합성(배경음악은 `tools/music_synth.py`로 만든 임시곡). 출처와 변환 내역은 `SandBox/HelloWorld_WwiseProject/Originals/SFX/CREDITS.txt`.
