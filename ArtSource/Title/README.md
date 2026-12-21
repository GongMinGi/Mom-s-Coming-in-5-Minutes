# 엄마 오기 5분 전!

Unity에서 [완성 화면](../../Assets/Title/TitleScreen_Wide.png)을 한 장으로 쓰거나 [배경](../../Assets/Title/TitleBackground_Wide.png)과 [투명 레이어](../../Assets/Title/TitleOverlay_Wide.png)를 같은 크기로 겹쳐 사용한다. 세 파일은 2560 × 1440이다. [로고](../../Assets/Title/TitleLogo.png)는 여백을 줄인 독립 이미지다.

## 배경과 제목 수정

1. Blender 5.2에서 `Title_Wide.blend`의 1프레임을 렌더링하고 `Assets/Title/TitleBackground_Wide.png`에 저장한다. `Football.fbx`는 따로 쓸 수 있는 지름 22cm의 축구공이다.
2. `CookieRun Bold.ttf`와 `CookieRun Black.ttf`가 있는 폴더를 지정해 프로젝트 루트에서 아래 명령을 실행한다. 기본 위치는 다운로드 폴더다. 첫 명령은 완성 화면과 투명 레이어를, 둘째 명령은 로고를 갱신한다. 폰트 파일은 저장소에 포함하지 않는다.

```powershell
./ArtSource/Title/title.ps1 -Fonts "$HOME/Downloads"
./ArtSource/Title/title.ps1 -Fonts "$HOME/Downloads" -LogoOnly
```

Windows용 PowerShell 7에서 실행한다. 제목의 위치와 크기는 `-WideX 700 -WideY 214 -WideScale 0.90`으로 조정할 수 있다.
