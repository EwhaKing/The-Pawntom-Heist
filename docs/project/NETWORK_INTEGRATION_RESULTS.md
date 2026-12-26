# 솔로 성공 탈출·2~4인 Photon 통합 검증

기준: `feature/qa`, `main@f9f2f11b` + 검증된 로컬 수정.
Unity 6000.3.19f1 / Photon Fusion 2. 같은 PC의 별도 프로세스를 실제 Photon Host/Client 세션으로 연결했다.

## 결과

| 인원 | 프로세스 | 결과 | 기본/최종 정산 | 생존/스폰 | 피어 간 최대 위치 차이 | 로비 복귀·Runner 정리 |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | MCP 제어 Editor Host | 통과 | 200 / 240 | 1 / 1 | 해당 없음 | 완료 |
| 2 | 개발 빌드 Host + Client 1 | 통과 | 200 / 240 | 2 / 2 | 0.000569m | 전원 완료 |
| 3 | 개발 빌드 Host + Client 2 | 통과 | 200 / 240 | 3 / 3 | 0.000437m | 전원 완료 |
| 4 | 개발 빌드 Host + Client 3 | 통과 | 200 / 240 | 4 / 4 | 0.000557m | 전원 완료 |

전원 생존 보너스 20%가 적용됐다. 전 피어의 결과 종류, 정산 행, 기본/최종 합계, 보너스 여부, 생존/스폰 인원, Runner 정리 결과가 일치했다. 체크포인트의 품종과 ParkourMode도 일치했고 스태미나 차이는 0이었다.

## 실행한 경로

1. Bootstrap → Lobby → Host 생성 및 실제 Client 참가.
2. 각 피어가 자기 캐릭터를 정상 선택 RPC로 선택. 2인은 서로 다른 2품종, 3인은 3품종, 4인은 4품종을 사용했다.
3. Client의 Ready RPC 반영, 전체 인원 등록·준비 완료 이후 Host의 정상 시작 요청.
4. Map 로드, 각 피어에서 전원 아바타 확인.
5. Host가 아바타를 0.4m 이동한 후 안정된 체크포인트를 모든 피어에서 캡처해 위치·품종·스태미나·파쿠르 상태를 비교.
6. 실제 스폰된 열쇠를 기존 `PlayerInteraction.TryPickupItem`의 거리·차폐·인벤토리 검사를 거쳐 획득. `VaultChest.RequestInteract`로 실제 열쇠 소비.
7. 미니게임 성공 콜백으로 금고를 열고 실제 캣닢 보상을 스폰. 같은 정상 획득 판정으로 캣닢을 주운 뒤 본부로 복귀.
8. 솔로는 Host, 2~4인은 **Client 1**이 `EscapeButtonInteraction.TryInteract`로 탈출 요청. 기존 `RuleManager`가 캣닢 소지·본부 생존자·요청자·쿨다운을 판정했다.
9. 성공 Result·정산을 전 피어에서 확인한 뒤 Host의 정상 로비 복귀 요청. 전 피어가 Lobby로 돌아오고 Runner가 null이 됐는지 확인. 별도 빌드는 자동 종료했다.

## 검증 범위와 한계

이는 **조건 준비를 지원한 실제 네트워크 통합 검사**다. 모의 Fusion 대역이나 성공 결과 강제 대입은 사용하지 않았고 인벤토리·정산 값도 직접 주입하지 않았다. 다만 아래 지원을 사용했으므로 사람이 처음부터 끝까지 플레이한 것으로 계산하지 않는다.

- 키보드 이동·경로 탐색 대신 상태 권한의 `NetworkCharacterController.Teleport`로 아이템·금고·본부 위치를 준비했다.
- 미니게임을 실제 입력으로 풀지 않고 정상 성공 콜백을 호출했다.
- 아이템 조준·E키 입력 대신 기존 Host 획득 판정 함수를 테스트 코드에서 호출했다. 거리·차폐·빈 슬롯·선점 판정과 월드 아이템 제거는 기존 코드대로 실행됐다.
- 별도 프로세스는 `-batchmode -nographics` 개발 빌드였다. UI 배치·텍스처·캐릭터 애니메이션·동영상의 시각 검수가 아니다.
- 같은 PC, 각 인원 1회씩 확인했다. 다른 PC/회선, 지연·손실, 반복 수십 회, 단절·재접속·Host 종료는 별도 검사다.
- 파쿠르 체크포인트의 상태는 None이었다. 실제 벽 타기·철봉·턱 넘기의 2인 화면 동기화 및 환풍구의 예측 충돌 검증을 대신하지 않는다.
- 성공 조건을 기술적으로 통과할 수 있음을 확인한 것이며, 솔로 난이도·재미·기획상 포함 결정은 별도다.

## 도구와 빌드

`DevelopmentNetworkProbe.cs`는 Editor 또는 Development Build에서만 컴파일된다. 일반 실행에서는 오브젝트를 생성하지 않는다. MCP의 명시적 `Begin(...)` 호출이나 `--pawntom-qa-*` 옵션이 있을 때만 실행되며 별도 제어 서버를 열지 않는다.

검증용 Windows x64 개발 빌드: MCP 빌드 작업 `build-c78bda429a`, 21.85초, 230.26MB, 오류 0건·경고 4건. 빌드 실행 파일·로그·로컬 연결 토큰은 저장소에 포함하지 않는다.

솔로와 빌드는 Unity MCP로 제어했다. 두 번째 Play 전환에서 MCP WebSocket 재연결이 불안정해져, 멀티플레이는 같은 검증 코드가 포함된 별도 Host/Client 개발 빌드로 수행했다. 이후 MCP로 Editor PlayMode를 종료했다. 컴퓨터 화면 직접 조작은 사용하지 않았다.

## 재현과 증거

저장소의 다음 디렉터리에 각 피어의 `host.json`, `clientN.json`, `summary.json`을 보존했다. 원시 실행 로그와 프로세스 ID·로컬 경로 파일은 제외했다.

- `docs/qa/week35/solo`
- `docs/qa/week35/2p`
- `docs/qa/week35/3p`
- `docs/qa/week35/4p`

`summary.json`은 피어 간 비교 결과이며 네 세션 모두 `passed=true`와 `allRunnersCleared=true`다. `python tools/qa/analyze_network_probe.py docs/qa/week35/2p`처럼 원시 JSON을 다시 비교할 수 있다. 위치 허용 오차는 0.1m였고 실제 최대 차이는 전부 0.001m보다 작았다.

재현할 때는 Development Build를 만든 뒤 다음 인자를 준다. Host가 로비를 생성한 후 Client를 실행하고 같은 세션에서는 방 이름·인원·출력 디렉터리를 동일하게 맞춘다. Client는 `client1`부터 필요한 수만큼 실행하며 품종은 1~3으로 구분한다. 인원 1은 Host만 실행하면 된다. 재실행에는 새 방 이름·새 출력 디렉터리를 사용한다.

```powershell
& '<개발 빌드 exe>' -batchmode -nographics -logFile '<QA 디렉터리>/host.log' --pawntom-qa-peer host --pawntom-qa-room qa_unique_room --pawntom-qa-count 2 --pawntom-qa-cat 0 --pawntom-qa-output '<QA 디렉터리>'
& '<개발 빌드 exe>' -batchmode -nographics -logFile '<QA 디렉터리>/client1.log' --pawntom-qa-peer client1 --pawntom-qa-room qa_unique_room --pawntom-qa-count 2 --pawntom-qa-cat 1 --pawntom-qa-output '<QA 디렉터리>'
```

## 원격과의 비교

최신 `origin/main`을 fetch해 기준 커밋 `f9f2f11b`와 동일함을 확인했다. 파쿠르 시험 씬은 직렬화 ID·순서 변화가 있지만 기존 오브젝트 경로·위치·회전·스케일·충돌 크기를 비교했을 때 삭제나 지형 변경이 없고 `PassageExamples` 아래의 예시만 추가됐다. 창틀은 구조물 프로토타입이며 전용 슬라이딩 기능 완료로 표시하지 않는다.

최종 소스에서 Lobby / Network / Stage / Player EditMode 테스트를 다시 실행해 **492/492 통과**, 실패·스킵 0을 확인했다. MCP 작업 ID는 `38e55b0c371248bf8aebe58c6bf4e892`이며 결과는 `docs/qa/week35/editmode.json`에 보존했다.
