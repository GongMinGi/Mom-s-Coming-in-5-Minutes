# House 통합 라운드

메인 메뉴에서 시작하거나 `Assets/Scenes/House.unity`를 연다. 통합 전 House와 메타 파일은 Git 커밋 `1b7541cdade8`에서 확인할 수 있다. `House_Original`, `House_Polishing`, `House_MomAdded`는 각자 유지한다. 빌드에는 MainMenu와 통합 House만 등록한다.

## 오프닝과 타이머

아이의 양발 사이에서 두 번 튄 축구공이 창문 위 벽을 맞고 주 화분을 친다. `HouseKickoff`는 카메라를 아이 눈 위치에 고정한 채 공이 날아가는 동안 시선만 공을 따라 돌린다. 탁자에서 화분이 떨어질 방향에 맞춰 충돌 위치와 벽 반사점을 역산한다. 화분과 공은 충돌 후부터 물리로 움직인다. 공은 쓰레기 수와 의심도에 포함되지 않으며 내비메시를 깎지 않는다. 탁자 위에서 쉬던 Smirk는 실제 파손 이벤트를 받으면 `sfx_cat_annoyed`를 한 번 재생하고 JumpDown으로 뛰어내린다. 고양이 전용 바닥에 착지한 뒤 기존 배회를 재개한다.

House의 플레이어는 눈높이 1m, 캡슐 높이 1.15m, 중심 높이 0.575m다. 바닥에서 점프하면 1.2m 올라가며 천장 높이 2.6m에 닿지 않는다. 낮은 장애물에 머리가 부딪히면 즉시 하강한다.

주 화분이 실제로 깨지면 기존 `VaseRepairMinigame_Countdown`의 반응 자막 → 문자 알림음/휴대전화 → 05:00 확대/상단 이동 연출을 재생한다. 타이머는 수리 중에도 실제 시간으로 진행하며, 화분 수리만으로 초기화되지 않는다. ESC 메뉴를 열면 라운드와 컷신, 효과음이 일시정지된다.

- 개발 환경에서는 **F8**로 문자와 타이머 연출을 건너뛴다.
- **F9**로 타이머를 즉시 종료한다. 통합 씬은 개발용 버튼을 숨긴다.
- `HouseMomSequence.FinishCountdownNow()`는 UnityEvent나 컴포넌트 컨텍스트 메뉴에서도 호출할 수 있다.

## 흙 청소와 바닥에 내려놓기

- 쓰레받이나 빗자루를 조준하고 **E**를 누르면 두 도구를 함께 든다. 흙이 다 쏟아지면 흙더미에 **E**를 눌러 한 화분 분량을 한 칸에 담는다. 쓰레기통에 **E**를 눌러 비울 때 흙 한 묶음당 의심도가 2점 내려간다. 도구는 원래 자리에 표시된 테두리에서 반납한다.
- 화분, 뽑은 식물, 화분 조각을 든 상태에서 가까운 빈 바닥을 조준하고 **E**를 누른다. 정면을 보고 누르면 앞쪽 빈자리를 찾는다. 공간이 없으면 손에 유지한다. 내려놓은 물건은 다시 **E**로 집는다.
- 탁자와 베란다의 빈 화분 자리, 식물을 심을 화분, 조각을 놓을 탁자와 소파 밑을 조준하면 해당 상호작용이 우선한다.

## 귀가와 판정

귀가 컷신이 시작되면 해당 라운드가 끝날 때까지 고양이가 광분하지 않는다. 하악질과 도주, 착지 후 발동할 분노를 즉시 해제한다. 품에서 내려놓거나 플레이어가 가까이 가도 다시 발동하지 않는다. 공중에 있으면 현재 점프를 마치고 평소처럼 배회하고 쉰다. 귀가 후에는 고양이가 화분이나 소품을 밀지 않는다.

00:00에는 수리와 고양이 포획을 해제하고, 의심도/집 상태를 확정하고, 소파 옆 현관을 바라보는 위치로 플레이어를 이동한다. 엘리베이터 도착, 문 열림, 역광과 연기, 엄마의 걸음과 얼굴 클로즈업에 이어 `sfx_doorlock_success`가 들린다. 현관을 열고 `Mom_Expressions` 프리팹의 `Walk`로 엄마를 입장시킨다. 첫 대화 직전에 API 키를 입력한다. 키는 파일이나 PlayerPrefs에 저장하지 않는다. 모델과 타임아웃은 `Mom homecoming sequence > MomCinematicDialogueView`에서 설정한다. 한글 IME는 채팅할 때만 켠다. 엄마가 단서를 발견하거나 의심스러운 점을 물을 때 `sfx_mom_suspicious`를 한 번 재생한다. **Enter** 또는 **↑**로 전송한다. 한글 조합 중 Enter는 전송으로 처리하지 않는다. 네트워크 오류는 같은 대답을 재전송할 수 있고, 실패한 요청은 대답 횟수를 소비하지 않는다.

대화의 마지막 자막과 몸짓이 끝나면 판정에 따라 연출한다. `Caught`에서는 `sfx_final_scolding`과 실패 장면을 재생한다. `Happy`에서는 볼에 도장을 찍은 뒤에 소파에서 피자를 먹는 장면으로 이어진다. `HalfCaught`와 `Confession`은 기존 대사와 몸짓으로 마친다. 모두 메인 메뉴로 돌아간다.

## 실시간 연출 에셋

`HouseCutPlayer`는 House 안에 전용 무대와 카메라를 만들고 캐릭터의 Generic 클립과 표정, 소품, 카메라, 음향을 같은 시간축에서 재생한다. 현관부터는 실제 집에 있는 엄마와 플레이어 카메라로 전환한다. 세 장면 모두 MP4 재생에 의존하지 않는다. 원본과 차이가 있는 부분은 URP 조명과 그림자, 다섯 겹의 절차적 연기, 피자 한입 전후 메시 교체다.

- `Assets/HouseCuts`에 FBX, 팔레트, 재질, 카메라와 소품 트랙, 효과음이 있다. 저장된 씬은 별도 설치 없이 실행된다.
- 해피엔딩은 30fps 기준 도장이 찍히는 62프레임(2.07초)에 `Assets/Audio/BGM/bgm_happy_ending.mp3`를 원속도로 재생한다. 원본 파일 `zec53-fun-and-quirky-comedy-whimsical-comedic-background-ending-363784 (1).mp3`의 앞 무음 0.52초를 포함해 첫 음은 78프레임 부근에 들린다. 273프레임 윙크 때 잔향이 남고, 타이틀로 돌아가기 직전 0.15초 동안 남은 소리를 줄인다.
- 해피엔딩의 효과음은 `HappyCut/Tools/score.py`에서 음표와 반주만 음소거해 생성한 `HappyFoley.wav`다. 기존 음악이 들어간 `Happy.wav`는 원본 비교용으로 남겼다. 새 음악은 BGM 설정을, 발걸음과 도장, 피자, 윙크 소리는 효과음 설정을 따른다.
- 원본 작업 공간에서 Blender 5.2의 백그라운드 모드로 `ArtSource/HouseCuts/export.py`와 `ball.py`를 실행하면 다시 추출할 수 있다. 첫 스크립트는 Game 폴더 옆의 MomArrival, FailCut, HappyCut 원본을 사용하고 두 번째는 Kid 원본을 사용한다. 실패 캐릭터는 FailCut/Unity에 있는 기존 FBX와 팔레트를 복사한다.
- 축구공은 지름 22cm에 2,520삼각형이며, Smirk의 밝은 털색과 짙은 회보라색을 썼다. 아이의 1인칭 하체는 5,838삼각형이다. 엄마 55본, 아이 22본, 고양이 39본과 기존 팔레트를 유지한다.

## 의심도 연결

엄마가 대화를 시작하면 오른쪽 위에 **엄마 의심도**가 뜬다. 집을 확인하러 이동하는 동안에도 현재 점수와 말투 단계를 표시한다. 대화 중 점수는 `MomSuspicion.Total`을, 막대의 최대값은 대화에 적용된 `caughtThreshold`를 사용한다. 모순이 새로 드러나거나 해소되면 막대가 부드럽게 움직이고 증감량이 잠시 뜬다. API 키 입력, 일시정지, 엔딩 장면에서는 숨긴다.

`MomsComing.MomAI.GameplaySuspicionManager.Instance`는 Play와 새 화분 라운드마다 초기화되는 싱글톤이다.

```csharp
var suspicion = GameplaySuspicionManager.Instance;
suspicion.AddSuspicion(10, "시끄러운 행동");
suspicion.ReduceSuspicion(5, "흔적 정리");
// 한 라운드에 한 번만 반영할 정리 행동에는 고유 ID를 사용한다.
suspicion.RecordAction("clean:unique-object", -5);
```

현재 연결: 실제 화분 파손 +60, 수리 완료 -35, 쓰레기통 정리 -2/물건, 빨래통 정리 -3/물건. 점수는 0 아래로 내려가지 않으며, 정리 보상은 같은 물건으로 중복 수령할 수 없다. `CaptureForConversation()`으로 값이 확정되면 새 라운드 전까지 뒤늦은 물리/정리 이벤트를 무시한다.

AI에는 기존 테스트의 페르소나/관찰/판정 프로토콜을 사용한다. 초기 의심도와 같은 파손 관찰을 이중 합산하지 않도록 초기 의심도는 관찰 점수의 최저 기준으로 적용한다. 대화 중 모순·회피·태도 점수는 기존 규칙대로 추가된다.

## 배치 검증

- `-executeMethod HouseMomSequenceValidation.RunMeter`는 오프라인 대화에서 모순 추가와 해소, 최대 점수에 따라 의심도 바와 감정 단계가 일치하는지 확인한다.
- `-executeMethod HouseMomSequenceValidation.RunInteractions`는 오프닝 후 실제 흙을 담고 버리는 과정, 의심도 반영, 빈 바닥과 막힌 바닥, 조각·화분·식물의 재수거와 원래 자리 복귀를 검사한다.
- `-executeMethod HouseMomSequenceValidation.RunCatArrival`은 하악질, 도주, 포획, 도약 중 각각 귀가를 시작해 광분이 멈추고 다시 발동하지 않는지 확인한다.
- `-executeMethod HouseMomSequenceValidation.RunPhysics`는 1인칭 공 추적, 두 캡슐 높이에서의 실제 머리 충돌, 오프닝과 탁자 교체 및 베란다 파손 후 조각별 바닥 도달과 줍기 상태를 검사한다.

Unity 6000.7.1f1에서 `-batchmode -projectPath <project>`와 함께 다음 진입점을 사용한다.

- `-executeMethod HouseCutSetup.Install -quit`은 에셋을 다시 추출한 뒤 통합 House 참조와 재질을 갱신하고 저장한다.
- `-executeMethod HouseMomSequenceValidation.Run`은 발차기, 반사, 실제 파손, 고양이 도약, 문자, 타이머, 귀가, 오프라인 대화 및 양쪽 엔딩의 모든 프레임을 검사한다. 그래픽 모드에서는 `Logs/House-*.png`에 중립광과 거실 측광 비교 및 주요 장면을 저장한다.
- `-executeMethod HouseMomSequenceValidation.RunDuringRepair`는 수리 도중 타이머를 종료한다.
- `-executeMethod HouseMomSequenceValidation.RunOutcomes`는 두 최종 판정을 각각 주입하고 실제 대화 종료 이벤트, 컷신, 일시정지와 타이틀 복귀를 검사한다.
- `-executeMethod MenuFlowValidation.Run`은 타이틀, 설정, 게임 진입, 재시작과 메뉴 복귀를 검사한다.
- 일반 에디터에서는 Tools 메뉴의 Preview Mom Sequence (Offline)로 대화를 미리 볼 수 있다. 검증은 실제 API 호출을 보내지 않는다.
