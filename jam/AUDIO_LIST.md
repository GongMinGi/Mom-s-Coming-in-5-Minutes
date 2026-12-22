# 오디오 목록

이름 규칙: `bgm_장면_분위기` / `sfx_분류_세부`. 위치: `Assets/Audio/BGM/`, `Assets/Audio/SFX/`.
설명은 원본 한글 파일명을 기준으로 적었습니다.

## 현재 씬 연결 현황

`feature/sfx-english-names`의 44개와 `develop`에서 추가한 아이 비명 1개를 합쳐 총 45개다. 이 중 배경음 2개와 효과음 29개가 연결돼 있다. 집계 범위는 `Assets/Audio/BGM`과 `Assets/Audio/SFX`다.

빌드에서 메인 메뉴로 시작하면 `House_Polishing`으로 이동한다. 엄마의 입장과 대화가 있는 `House_MomAdded`는 별도 씬이다.

| 구간 | 재생 조건 |
|---|---|
| 배경음 | MainMenu의 Music에 타이틀 곡, GameMenu 프리팹의 Music에 플레이 곡을 연결했다. 두 곡 모두 스트리밍으로 반복한다. |
| 메뉴 | 버튼과 슬라이더에 커서가 가면 이동음, 선택과 뒤로 가기에는 결정음과 취소음이 난다. ESC 메뉴에서는 게임 효과음이 멈추고 배경음과 UI 소리는 유지된다. |
| 문과 창문 | 아이 방은 나무문, 베란다는 미닫이문, 거실·외창·아이 방은 창문, 수납장 등 나머지 개폐부는 일반 문 소리를 쓴다. 초기 배치와 같은 상태 재요청은 무음이다. |
| 고양이 | 배회 중 쉬거나 간식을 먹을 때 울고, 경계가 분노로 바뀌면 하악질한다. 잡히면 짜증 소리, 앞발을 휘두를 때 짧은 비명이 난다. 걷기와 도주는 이동 중에만 들리고 도약과 포획 해제 시 착지음을 쓴다. |
| 이동과 물건 | 플레이어가 땅에 발을 딛고 움직일 때 맨발 소리가 난다. 옷, 청소 도구, 간식, 털, 식물·화분, 조각, 본드는 획득·배치가 성공했을 때 소리를 낸다. 쓰레기를 담을 때는 빗자루 소리를 쓴다. |
| 화분 | 깨지면서 파손음과 파편 소리가 나고 조립 도중 무너지면 파편 소리가 난다. 조립을 시작하면 결정음, 조각을 맞추면 짧은 삑, 수리 실패에는 경고음, 성공에는 성공음이 난다. 접착 제한 시간의 마지막 3초와 시간 만료에 짧은 삑과 긴 삑을 쓴다. |
| 카운트다운 실험 씬 | VaseModifying_Countdown과 VaseRepairMinigame_Countdown에서 엄마의 문자가 나타날 때 알림음, 남은 30초 동안 초침, 마지막 3초에는 짧은 삑, 0초에는 긴 삑이 난다. House_Polishing에는 카운트다운을 추가하지 않았다. |

### 병합 후 미연결 효과음 14개

기존에 보류한 13개와 새로 들어온 아이 비명 1개다. 아래 파일은 프로젝트에만 있고 게임에서 재생하지 않는다.

#### 엄마 씬에서 연결할 수 있는 3개

| 파일 | 용도 | 재생 후보 시점 |
|---|---|---|
| `sfx_doorlock_success.mp3` | 도어락 잠금 해제 | `HouseMomSequence.EnterHouse`에서 현관문 잠금이 풀린다는 자막이 나올 때 |
| `sfx_mom_suspicious.wav` | 엄마의 의심 | `MomActionDirector`에서 엄마가 집 안을 확인하며 `MomMood.Inspecting` 표정으로 바뀔 때 |
| `sfx_final_scolding.mp3` | 마지막 꾸중 직전 | `Ending.Caught`에서 엄마가 아이에게 다가와 `MomPose.Threaten` 동작을 시작하기 직전 |

#### 해당 동작이나 재생 시점이 정해지지 않은 11개

| 파일 | 용도 | 보류 이유 |
|---|---|---|
| `sfx_doorlock_beep.mp3` | 도어락 입력 | 잠금 해제 자막만 있고 번호를 누르는 단계는 없다. |
| `sfx_door_kick.mp3` | 문 걷어차기 | 현관문을 정상적으로 여닫는다. |
| `sfx_envelope_pickup.mp3` | 봉투 줍기 | 비상금 봉투 오브젝트와 줍기 동작이 없다. |
| `sfx_envelope_open.mp3` | 봉투 열기 | 봉투를 여는 동작이 없다. |
| `sfx_money_discovery.mp3` | 돈 발견 | [비상금 이벤트](MOM_AI.md)는 봉투 구현 전까지 보류 중이다. |
| `sfx_step_shoes.mp3` | 가죽 신발 발걸음 | 엄마가 걷는 동작은 있지만 가죽 신발을 신고 걷는 구간이 지정되지 않았다. 기존 등장 영상에는 발소리가 들어 있다. |
| `sfx_man_scream.mp3` | 성인 남자 비명 | 성인 남자가 비명을 지르는 장면이 없다. |
| `sfx_boy_scream.mp3` | 아이 비명 | `develop`에서 추가됐다. 아이가 비명을 지르는 시점은 정해지지 않았다. |
| `sfx_horror_01.mp3`, `sfx_horror_02.mp3`, `sfx_horror_03.mp3` | 공포 연출 3종 | 각 파일을 어느 장면에서 재생할지 정해지지 않았다. |

이미 연결된 효과음도 씬에 따라 차이가 있다. `House_MomAdded`에서는 문자 알림이 재생된다. 카운트다운 실험 씬에 있는 마지막 30초의 초침과 종료 알림은 이 씬에 연결되지 않았다.

### 조절과 확인

- `Assets/Resources/GameSounds.asset`에서 효과음별 Volume, Start, Duration, Gain을 편집한다. 시간 단위는 초이며 Duration이 0이면 끝까지 사용한다. 원본 파일을 유지한 채 재생 시 일부 효과음의 앞부분과 길이, 음량을 조절한다.
- 전체·음악·효과음 설정은 두 장면에서 공유된다. Unity 배치 모드의 `-executeMethod MenuFlowValidation.Run`으로 메뉴 왕복, 소리 설정, 리스너와 배경음 전환을 검사한다.

## BGM

| 파일 | 설명 | 원본 |
|---|---|---|
| `bgm_title.mp3` | 타이틀 화면 음악 | title_music.mp3 |
| `bgm_gameplay.mp3` | 인게임 플레이 음악 | Mom5min_BGM_final.mp3 |

## SFX

### 문
| 파일 | 설명 |
|---|---|
| `sfx_door_open.mp3` | 문 여는 소리 |
| `sfx_door_close.mp3` | 문 닫는 소리 |
| `sfx_door_wood_open.mp3` | 나무문 여는 소리 |
| `sfx_door_wood_close.mp3` | 나무문 닫는 소리 |
| `sfx_door_kick.mp3` | 문 걷어차는 소리 |
| `sfx_door_veranda.mp3` | 베란다 문 소리 |
| `sfx_doorlock_beep.mp3` | 현관 도어락 삑 소리 |
| `sfx_doorlock_success.mp3` | 현관 도어락 열림 성공 소리 |
| `sfx_window_open.mp3` | 창문 여는 소리 |
| `sfx_window_close.mp3` | 창문 닫는 소리 |

### 고양이
| 파일 | 설명 |
|---|---|
| `sfx_cat_meow.mp3` | 고양이 일반 울음 |
| `sfx_cat_annoyed.mp3` | 고양이 짜증 소리 |
| `sfx_cat_hiss.mp3` | 고양이 하악질 |
| `sfx_cat_scream.mp3` | 고양이 비명 |
| `sfx_cat_land.mp3` | 고양이 착지 |
| `sfx_cat_run.mp3` | 고양이 달리기 |
| `sfx_cat_walk.mp3` | 고양이 걷기 |

### 발걸음 / 아이템 / 청소
| 파일 | 설명 |
|---|---|
| `sfx_step_barefoot.mp3` | 맨발 걷는 소리 |
| `sfx_step_shoes.mp3` | 가죽 신발 걷는 소리 |
| `sfx_item_pickup.mp3` | 물건 집기 |
| `sfx_item_drop.mp3` | 물건 놓기 |
| `sfx_broom_sweep.mp3` | 빗자루 쓰는 소리 |
| `sfx_pot_break_01.wav` | 항아리 깨지는 소리 |
| `sfx_pot_scattering.mp3` | 항아리 파편 흩어짐 |
| `sfx_envelope_open.mp3` | 봉투 열기 |
| `sfx_envelope_pickup.mp3` | 봉투 줍기 |
| `sfx_money_discovery.mp3` | 돈 발견 |

### 엄마 / 연출
| 파일 | 설명 |
|---|---|
| `sfx_mom_suspicious.wav` | 엄마가 의심하는 소리 |
| `sfx_final_scolding.mp3` | 마지막 혼나기 직전 |
| `sfx_man_scream.mp3` | 성인 남자 비명 |
| `sfx_boy_scream.mp3` | 아이 비명 |
| `sfx_horror_01.mp3` | 공포 연출 1 |
| `sfx_horror_02.mp3` | 공포 연출 2 |
| `sfx_horror_03.mp3` | 공포 연출 3 |
| `sfx_phone_notify.mp3` | 휴대폰 알림 소리 |
| `sfx_clock_tick.wav` | 시계 초침 소리 |

### UI
| 파일 | 설명 |
|---|---|
| `sfx_ui_cursor.mp3` | 커서 이동 |
| `sfx_ui_confirm.mp3` | 결정 버튼 |
| `sfx_ui_cancel.mp3` | 취소 버튼 |
| `sfx_ui_success.mp3` | 성공 효과음 |
| `sfx_ui_warning.mp3` | 경고음 |
| `sfx_ui_beep_short.wav` | 짧은 삑 소리 |
| `sfx_ui_beep_long.wav` | 긴 삑 소리 |
