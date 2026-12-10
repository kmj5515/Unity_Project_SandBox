# Unity3D_SandBox

Unity 6 샌드박스. 쿼터뷰 마을을 걸어 다니며 옷을 갈아입고, 장소·날씨에 따라 소리가 바뀌는 작은 데모 위에서
기반 시스템(에셋 로더, 맵 저작 도구, Wwise 사운드)을 설계·검증한다.

| 시스템 | 위치 | 문서 |
|---|---|---|
| AssetLoader — Addressables 공유·지연 해제 로더 | `SandBox/Assets/AssetLoader` | [docs/asset-loader.md](docs/asset-loader.md) |
| MapTool — 격자 기반 맵 저작 도구 | UPM `com.kmj5515.maptool` v1.2.0 | [docs/maptool.md](docs/maptool.md) |
| Audio — Wwise 사운드 서비스, 존·발소리·볼륨·날씨 | UPM `com.kmj5515.audio(.wwise)` v1.1.0 | [docs/audio-wwise.md](docs/audio-wwise.md) |
| 설계 판단과 성과 정리 | — | [docs/portfolio.md](docs/portfolio.md) |

## 요구 사항

- Unity **6000.3.30f1** (URP, Input System, UI Toolkit)
- **git이 PATH에 있어야 한다** — UniTask·MapTool·Audio·Wwise Addressables를 git URL로 받는다
- Wwise 2026.1.5는 **소리를 고칠 때만** 필요하다. 생성된 뱅크(`Assets/WwiseData`)가 커밋되어 있어 Wwise 없이도 소리가 난다

## 데모 실행

마을 데모는 라이선스 에셋으로 만들어서 저장소에 없다(gitignore). 에셋이 있으면 직접 만든다.

1. 에셋 스토어에서 받아 임포트
   - OccaSoftware *Low Poly Fantasy Village* → `Assets/OccaSoftware/Low Poly Fantasy Village`
   - Cookii Studio *3D Low-Poly Modular Chibi Everyday Citizens* → `Assets/Cookii Studio/…`
2. `Tools/AvatarDress/Chibi 콘텐츠 생성` → 캐릭터·옷 Addressables 콘텐츠
3. `Tools/Demo/마을 데모 맵 생성` → `Assets/LocalContent/Village/Demo/VillageDemo.unity`가 열린다
4. 플레이

| 동작 | 키보드·마우스 | 패드 |
|---|---|---|
| 이동 | WASD / 방향키 | 왼쪽 스틱 |
| 카메라 회전 | Q / E | LB / RB |
| 줌 | 휠 | 오른쪽 스틱 위아래 |
| 옷 갈아입기 | C | Y |
| 일시정지 메뉴 (볼륨, 종료) | Esc | Start (닫기 B) |
| 디버그: 로더 통계 / 날씨 관리자 | F1 / F2 (개발 빌드만) | — |

## 테스트

`Window > General > Test Runner` → EditMode 399개(엔진 없이 몇 초), PlayMode 4개(실제 Wwise 엔진).
명령줄: `Unity -batchmode -nographics -projectPath SandBox -runTests -testPlatform EditMode -testResults results.xml`

빌드 전에는 검증 게이트 세 개가 돈다 — Wwise 이름, 날씨·일시정지 이름, 맵. 오류가 있으면 빌드가 멈춘다.

## 음원

모두 CC0. 출처와 변환 내역은 `SandBox/HelloWorld_WwiseProject/Originals/SFX/CREDITS.txt`.
