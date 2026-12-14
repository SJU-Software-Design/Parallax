<p align="center">
  <img src="projects/all-stages/Assets/Parallax/Shared/Branding/ParallaxIcon.png" alt="Parallax 공식 로고" width="176">
</p>

<h1 align="center">Parallax</h1>

<p align="center"><strong>주사위 하나로 뜨거운 햇볕을 피할 수 있을까요?</strong></p>

**Parallax**는 원근과 그림자로 길을 만드는 1인칭 퍼즐 게임입니다. 물체를 멀리 놓으면 커지고, 가까이 놓으면 작아집니다.

발밑의 주사위를 집고 먼 벽을 바라보세요. 화면 속 주사위는 같은 크기로 보입니다. 그런데 내려놓고 다가가 보면 어느새 키보다 커져 있습니다. 이제 그 주사위가 드리운 그늘을 따라 걸어 보세요.

<p align="center">
  <img src="docs/tutorial-stage3-review/02-grown-dice-shadow-route.png" alt="커다란 주사위가 통로에 드리운 그늘" width="32%">
  <img src="docs/museum-nike-discovery-review/03-released.png" alt="조명이 비추는 미술관의 니케 조각상과 벽면 윤곽" width="32%">
  <img src="docs/review/detail-polish-20261129/after/09-beach-workspace.png" alt="파라솔 너머로 바다가 보이는 그림자 배 제작소" width="32%">
</p>

## 주사위에서 달까지

**미술관**에서 니케 조각상을 조명 쪽으로 옮기면 벽에 드리운 날개가 점점 커집니다. 초상화 앞에서는 몇 걸음 물러나 보세요. 흩어져 있던 눈과 코와 입이 한 얼굴로 보이는 자리가 있습니다.

**해변**에서는 그늘이 곧 길입니다. 파라솔을 어디에 놓아야 물 위를 건널 수 있을까요? 선착장에서는 흩어진 그림자 조각을 모아 직접 올라탈 배를 만듭니다.

**일식**을 만드는 마지막 퍼즐에서는 처음 주사위를 집었던 것처럼 달을 들어 올립니다. 달이 태양을 조금씩 가릴 때마다 발밑의 빛도 함께 사라집니다.

## 플레이하기

- **[Windows 체험판 0.29.2 다운로드](https://github.com/SJU-Software-Design/Parallax/releases/tag/complete-harbor-preview-20261117)** · ZIP 파일의 압축을 모두 풀고 `Parallax.exe`를 실행하세요. Unity 설치 없이 출항까지 플레이할 수 있습니다.
- **[전체 게임 실행 방법](#소스에서-실행하기)** · 현재 소스를 Unity에서 열거나 Windows용으로 빌드하면 일식과 사막 엔딩까지 플레이할 수 있습니다.

### 기본 조작 · 통합판

| 동작 | 키 또는 마우스 |
| --- | --- |
| 이동 · 시점 조절 | `W` `A` `S` `D` · 마우스 이동 |
| 점프 | `Space` |
| 물체 잡기 · 놓기 | 왼쪽 클릭으로 잡고 다시 클릭해 놓기 |
| 들고 있는 물체 회전 | 오른쪽 버튼을 누른 채 마우스 이동 |
| 잡기 취소 · 상호작용 | `Backspace` · `E` |
| 힌트 · 조작 안내 | `H` · `K` |
| 현재 구간 다시 시작 · 일시정지 | `R` · `Esc` |

진행 상황은 체크포인트에 저장됩니다. 시작 화면에서 **이어하기**를 선택하면 마지막 체크포인트에서 다시 시작합니다. **환경설정**에서 조작키와 마우스 감도를 바꿀 수 있습니다.

## 소스에서 실행하기

Unity Hub에서 **Unity 6000.3.24f1**을 설치하세요. 프로젝트는 Built-in 렌더 파이프라인을 사용합니다.

**Unity 에디터**에서 플레이하려면 [`projects/all-stages`](projects/all-stages)를 프로젝트로 열고 [`MainMenu.unity`](projects/all-stages/Assets/Parallax/Shared/Scenes/MainMenu.unity)를 실행하세요.

**Windows x64**용 실행 파일을 만들려면 Windows Build Support (Mono)를 설치한 뒤 저장소 루트의 [`run-complete.cmd`](run-complete.cmd)를 실행하세요. PowerShell에서는 용도에 맞춰 아래 명령 중 하나를 실행해도 됩니다.

```powershell
# 빌드 후 게임 시작
.\scripts\run-complete.ps1 -Run

# 실행 파일만 빌드
.\scripts\run-complete.ps1 -BuildOnly
```

기본 실행 파일은 `Builds\Latest\Tutorial\Parallax.exe`입니다. 스크립트는 별도 폴더에서 빌드하고, 소스가 같으면 이전에 성공한 빌드를 재사용합니다.

개별 스테이지를 테스트하려면 Windows PowerShell에서 `.\scripts\run-stage.ps1 -Stage Gallery` 또는 `.\scripts\run-stage.ps1 -Stage Beach`를 실행하세요. [해변 구간별 시작 옵션](projects/all-stages/README.md#해변-구간별-실행)도 지원합니다.

## 저장소 구조

| 경로 | 내용 |
| --- | --- |
| [`projects/all-stages/Assets/Parallax`](projects/all-stages/Assets/Parallax) | 튜토리얼, 미술관, 해변, 일식의 씬과 게임 로직 |
| [`Shared`](projects/all-stages/Assets/Parallax/Shared) · [`UI`](projects/all-stages/Assets/Parallax/UI) | 공통 이동과 물체 조작, 저장, 메뉴와 화면 안내 |
| [`scripts`](scripts) · [`tests`](tests) | 빌드와 실행 스크립트, 패키징 경로와 빌드 명령 테스트 |
| [`docs`](docs) | 조작 방식, 스테이지별 변경 기록과 검증 자료 |
| [`projects/gallery`](projects/gallery) | 미술관 단독 프로젝트 |

<details>
<summary>개발 기록과 에셋 출처</summary>

- [저장과 구간별 테스트 안내](docs/PlayerShellAndEnding.md) · [물체를 벽 가까이 옮길 때의 동작](docs/controls/held-contact-v2-fix.md) · [이전 버전 실행 및 검증 기록](https://github.com/SJU-Software-Design/Parallax/blob/8a6e291217206e0272746b23b31d0fd5da911fa0/README.md)
- [이전 Windows 배포본](https://github.com/SJU-Software-Design/Parallax/tree/8b45f3ac24fb89f2ab7a3758ed9934435b0118be/builds/archive) · [제작 도구와 소스 사본](https://github.com/SJU-Software-Design/Parallax/tree/8b45f3ac24fb89f2ab7a3758ed9934435b0118be/archive/work) · [이전 검증 자료](https://github.com/SJU-Software-Design/Parallax/tree/8b45f3ac24fb89f2ab7a3758ed9934435b0118be/artifacts/reports)
- [공식 로고](docs/Branding.md) · [공통 에셋](projects/all-stages/Assets/Parallax/Shared/ThirdParty/PlayerShellSources) · [미술관](projects/all-stages/Assets/Parallax/Gallery/ThirdParty) · [해변](projects/all-stages/Documentation/ThirdParty) · [일식](projects/all-stages/Assets/Parallax/Eclipse/ThirdParty) · [사막 모래 텍스처](projects/all-stages/Assets/Parallax/Eclipse/Resources/Eclipse/Selected/Ground092A_SOURCE.txt)

</details>
