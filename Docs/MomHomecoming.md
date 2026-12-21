# House_MomAdded 귀가 흐름

`Assets/Scenes/House_MomAdded.unity`를 열고 Play 한다. 가운데 창에서 API 키를 입력하고 **연결하기**를 누르면 기존 `MomConversationTest`와 같은 AI 프로토콜을 확인한 후 게임이 시작된다. 키는 파일이나 PlayerPrefs에 저장하지 않는다. 모델과 타임아웃은 `Mom homecoming sequence > MomCinematicDialogueView`에서 설정한다.

기존 IMGUI UI가 플레이 빌드에서도 키보드·마우스 입력을 받도록 Active Input Handling을 `Both`로 설정했다. 이동은 기존 Input System을 사용한다. 채팅 입력에만 한글 IME를 켜고, API 키 입력에는 끄며, 창을 닫으면 이전 모드로 복원한다.

주 화분이 실제로 깨지면 기존 `VaseRepairMinigame_Countdown`의 반응 자막 → 문자 알림음/휴대전화 → 05:00 확대/상단 이동 연출을 재생한다. 타이머는 수리 중에도 실제 시간으로 진행하며, 화분 수리만으로 초기화되지 않는다.

- **F8**: 개발 환경에서 문자/타이머 도입 연출 건너뛰기.
- **F9** 또는 오른쪽 위 **DEV F9 → 00:00**: 언제든 타이머 즉시 종료.
- `HouseMomSequence.FinishCountdownNow()`는 UnityEvent나 컴포넌트 컨텍스트 메뉴에서도 호출할 수 있다.

00:00에는 수리와 고양이 포획을 해제하고, 의심도/집 상태를 확정하고, 소파 옆 현관을 바라보는 위치로 플레이어를 이동한다. 현관을 열고 `Mom_Expressions` 프리팹의 `Walk`로 엄마를 입장시킨다. 그 뒤 영화 자막과 하단 채팅 바에서 대화한다. **Enter** 또는 **↑**로 전송한다. 한글 조합 중 Enter는 전송으로 처리하지 않는다. 네트워크 오류는 같은 대답을 재전송할 수 있고, 실패한 요청은 대답 횟수를 소비하지 않는다.

## 의심도 연결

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

Unity 6000.7.1f1에서 `-batchmode -projectPath <project>`와 함께 다음 진입점을 사용한다.

- `-executeMethod HouseMomSceneSetup.InstallBatch -quit`: 기존 집 오브젝트를 유지하며 시퀀스 참조를 연결/저장한다.
- `-executeMethod HouseMomSequenceValidation.Run`: 실제 낙하·문자·타이머·입장·API 창·대화 미리보기를 검사한다.
- `-executeMethod HouseMomSequenceValidation.RunDuringRepair`: 수리 중 타이머 종료를 검사한다.
- 일반 에디터에서 `-executeMethod HouseMomSequenceValidation.RunVisual`: API 창/커서 복원을 추가 확인하고 `Logs/MomSequence-*.png` 화면을 저장한 뒤 대화 미리보기를 유지한다. 이 모드에는 `-batchmode`를 붙이지 않는다.

검증용 대화 미리보기는 `UNITY_EDITOR`에서만 사용할 수 있으며 실제 API 호출을 보내지 않는다. 실제 키 인증/AI 응답은 사용자 키로 확인해야 한다.
