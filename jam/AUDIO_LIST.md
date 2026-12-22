# 오디오 목록

이름 규칙: `bgm_장면_분위기` / `sfx_분류_세부`. 위치: `Assets/Audio/BGM/`, `Assets/Audio/SFX/`.
설명은 원본 한글 파일명을 기준으로 적었습니다.

## 현재 씬 연결 현황

원본은 `feature/sfx-english-names`의 44개 파일이다. 메인 메뉴와 플레이 씬, 카운트다운 실험 씬에서 배경음 2개와 효과음 29개를 사용한다. 기존에 구현되지 않은 상호작용은 추가하지 않았다.

| 구간 | 재생 조건 |
|---|---|
| 배경음 | MainMenu의 Music에 타이틀 곡, GameMenu 프리팹의 Music에 플레이 곡을 연결했다. 두 곡 모두 스트리밍으로 반복한다. |
| 메뉴 | 버튼과 슬라이더에 커서가 가면 이동음, 선택과 뒤로 가기에는 결정음과 취소음이 난다. ESC 메뉴에서는 게임 효과음이 멈추고 배경음과 UI 소리는 유지된다. |
| 문과 창문 | 아이 방은 나무문, 베란다는 미닫이문, 거실·외창·아이 방은 창문, 수납장 등 나머지 개폐부는 일반 문 소리를 쓴다. 초기 배치와 같은 상태 재요청은 무음이다. |
| 고양이 | 배회 중 쉬거나 간식을 먹을 때 울고, 경계가 분노로 바뀌면 하악질한다. 잡히면 짜증 소리, 앞발을 휘두를 때 짧은 비명이 난다. 걷기와 도주는 이동 중에만 들리고 도약과 포획 해제 시 착지음을 쓴다. |
| 이동과 물건 | 플레이어가 땅에 발을 딛고 움직일 때 맨발 소리가 난다. 옷, 청소 도구, 간식, 털, 식물·화분, 조각, 본드는 획득·배치가 성공했을 때 소리를 낸다. 쓰레기를 담을 때는 빗자루 소리를 쓴다. |
| 화분 | 깨지면서 파손음과 파편 소리가 나고 조립 도중 무너지면 파편 소리가 난다. 조립을 시작하면 결정음, 조각을 맞추면 짧은 삑, 수리 실패에는 경고음, 성공에는 성공음이 난다. 접착 제한 시간의 마지막 3초와 시간 만료에 짧은 삑과 긴 삑을 쓴다. |
| 카운트다운 실험 씬 | VaseModifying_Countdown과 VaseRepairMinigame_Countdown에서 엄마의 문자가 나타날 때 알림음, 남은 30초 동안 초침, 마지막 3초에는 짧은 삑, 0초에는 긴 삑이 난다. House_Polishing에는 카운트다운을 추가하지 않았다. |

**파일만 추가한 13개**는 문 걷어차기, 도어락 입력·성공, 봉투 열기·줍기, 돈 발견, 가죽 신발 발걸음, 엄마 의심, 꾸중 직전, 남자 비명, 공포 연출 3종이다. 엄마 등장 영상은 이미 발소리와 음악이 포함되어 있어 그대로 둔다.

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
