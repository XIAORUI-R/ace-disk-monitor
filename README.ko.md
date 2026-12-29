[简体中文](README.md) | [繁體中文](README.zh-TW.md) | [English](README.en.md) | [日本語](README.ja.md) | [한국어](README.ko.md) | [Deutsch](README.de.md) | [Français](README.fr.md) | [Español](README.es.md) | [Português](README.pt.md) | [Русский](README.ru.md)

# ACE Disk Monitor

Windows용 작은 도구입니다. **ACE(AntiCheatExpert) 관련 프로세스**의 디스크 I/O를 실시간으로 확인하고, **비정상적인 쓰기**가 발생하면 알려 줍니다.

시스템 프로세스 I/O 카운터만으로 표시합니다. 인젝션, 후킹, 다른 프로세스 메모리 읽기/쓰기, 드라이버 로드/수정 등을 하지 않으며, 관리자 권한도 필요하지 않습니다.

> ⚠️ **면책 조항**
> 이 프로젝트는 시스템 API를 통해 로컬 프로세스의 I/O 카운터만 읽으며, **게임, 안티치트 구성 요소 또는 어떤 보안 소프트웨어와도 상호 작용하지 않습니다**. Tencent / ACE 공식과는 아무런 관련이 없습니다.
> 일부 게임의 서비스 약관에서는 타사 도구의 사용 자체가 논란이 될 수 있으므로, 사용 여부를 스스로 평가하고 그 위험을 감수하시기 바랍니다.
> 이 프로젝트는 MIT 라이선스에 따라 "있는 그대로(AS IS)" 제공되며, 명시적이든 묵시적이든 어떤 보증도 제공하지 않습니다.

---

## 주요 기능

- **ACE 프로세스 자동 탐지**: 프로세스 이름이 `^(SGuard|ACE-|AntiCheatExpert)`와 일치하거나, 실행 파일 경로에 `\AntiCheatExpert\`가 포함된 경우.
- **1초마다 샘플링**하며, 화면에 4가지 지표를 실시간으로 표시합니다:
  - 읽기 속도(MB/s)
  - 쓰기 속도(MB/s)
  - 읽기 IOPS(회/초)
  - 메타데이터 작업(회/초, `OtherOperationCount`로 근사)
- **쓰기에 대해서만 경고**(세 가지, 빨간 배너 + 알림음 + 로그):
  - **지속 쓰기**: 모든 ACE 프로세스의 합계 쓰기가 ≥ 10 MB/s이고 연속 ≥ 3초 지속
  - **급증 쓰기**: 단일 ACE 프로세스의 쓰기가 ≥ 60 MB/s
  - **누적 쓰기**: 한 세션에서 누적 쓰기가 ≥ 50 GB(세션당 한 번만 경고)
  - 읽기 속도, 읽기 IOPS, 메타데이터 작업은 **표시만 하고 경고하지 않습니다**: SSD 수명은 주로 쓰기에 의해 결정되며, 읽기는 마모를 거의 일으키지 않고, 대량 읽기는 대부분 게임 로딩이나 파일 검증 때문입니다.
- **적응형 기준선**: 각 세션 시작 후 60초 동안 조용한 샘플(읽기/쓰기 모두 < 3 MB/s)을 수집합니다. 샘플 수가 ≥ 20이면 유효 임계값을 `max(기본 임계값, 평균 + 2.5×표준편차)`로 높여, 기기 자체의 I/O 노이즈로 인한 오경고를 방지합니다. 샘플이 부족하거나 표준편차가 0이면 기본 임계값으로 돌아갑니다.
- **저부하 샘플링**: `NtQuerySystemInformation(SystemProcessInformation)`을 우선 사용해 한 번의 커널 쿼리(약 3 ms)로 전체 시스템 프로세스의 I/O 카운터를 가져옵니다. 시작 시 자체 프로세스의 `GetProcessIoCounters`와 비교하여 구조체 레이아웃을 자체 점검하고, 실패하면 자동으로 WMI `Win32_Process`(약 50 ms)로 폴백합니다. 화면의 "데이터 소스" 행에 현재 실제로 사용 중인 경로가 표시됩니다.
- **화면**: 상단 상태 바(상태 점 / 상태 텍스트 / 데이터 소스 / 시작 시 자동 실행 체크박스 / 시간), 지표 카드 4개, 최근 180초 읽기/쓰기 추세 그래프, 세션 정보(프로세스 수, 세션 시간, 누적 읽기, 누적 쓰기, 최대 읽기, 최대 쓰기, 경고 횟수), 현재 임계값 설명, ACE 프로세스 상세 정보.
- **트레이 상주**: 창 닫기 버튼을 누르면 트레이로 숨겨질 뿐입니다. 트레이 아이콘을 두 번 클릭하면 복원되고, 트레이 우클릭 메뉴에는 "메인 창 표시 / 모니터링 종료"가 있습니다.
- **단일 인스턴스**: 다시 실행하면 기존 창을 활성화하며, 두 번째 창을 열지 않습니다.
- **시작 시 자동 실행**: 체크하면 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`에 기록됩니다(값 이름 `ACE硬盘监控`, 값은 따옴표로 감싼 exe 전체 경로). 관리자 권한이 필요하지 않습니다.
- **로그**: `%LOCALAPPDATA%\AceDiskMonitor\log\yyyy-MM-dd.log`(날짜별로 추가 기록; 경고, 세션 시작/종료, 적응형 임계값 업데이트, 예외가 모두 기록됩니다).
- **전역 예외 처리**: UI 스레드와 비 UI 스레드의 처리되지 않은 예외를 모두 로그에 기록하며, 충돌 대화 상자를 띄우지 않습니다.
- **창 크기 조정**: 컨트롤 위치와 글꼴 크기가 비율에 따라 조정됩니다(최소 720×520).
- **의존성 없음**: Windows에 기본 포함된 .NET Framework 4.x에만 의존하며, 단일 파일로 컴파일됩니다. .NET SDK / Visual Studio / PowerShell을 설치할 필요가 없습니다.

## 화면

<!-- 실행 후 스크린샷을 docs/screenshot.png로 저장하고 다음 줄의 주석을 해제하세요 -->
<!-- ![screenshot](docs/screenshot.png) -->

| 영역 | 내용 |
|---|---|
| 상단 상태 바 | 상태 표시등, 상태 텍스트(ACE 프로세스 대기 중… / 모니터링 중 · ACE 프로세스 수 n / ⚠ 비정상적인 디스크 활동 감지), 데이터 소스, 시작 시 자동 실행 체크박스, 현재 시간 |
| 지표 카드 | 읽기 속도, 쓰기 속도, 읽기 IOPS, 메타데이터 작업 |
| 추세 그래프 | 최근 180개 샘플 지점(약 180초), 청록색 = 읽기, 노란색 = 쓰기 |
| 세션 정보 | 프로세스 수, 세션 시간, 누적 읽기, 누적 쓰기, 최대 읽기, 최대 쓰기, 경고 횟수 |
| 현재 임계값 | 현재 적용 중인 쓰기 경고 임계값을 실시간으로 표시(적응 후 업데이트됨) |
| ACE 프로세스 상세 | 각 ACE 프로세스의 PID, 읽기/쓰기 MB/s, 메타데이터 작업/초 |
| 경고 배너 | 조건이 충족되면 창 상단에 빨간 배경에 흰 글씨로 표시되며, 시스템 알림음이 함께 울립니다(지속되는 동안 12초마다 다시 경고) |

## 실행 환경

- Windows 10 / 11 x64(시스템에 기본 포함된 .NET Framework 4.x 사용)
- 관리자 권한 불필요
- 32비트 분기는 구조체 오프셋만 유지되어 있으며 **검증되지 않았으므로**, x64만 사용하는 것을 권장합니다

## 빠른 시작

### 방법 A: 컴파일된 프로그램 바로 실행

1. `build-exe.cmd`를 두 번 클릭하여 `ACE-Disk-Monitor.exe`를 생성합니다(또는 Release에서 exe를 다운로드합니다).
2. `ACE-Disk-Monitor.exe`를 두 번 클릭합니다.
3. 게임을 시작하거나 ACE 프로세스가 나타날 때까지 기다리면, 화면이 자동으로 "모니터링 중 · ACE 프로세스 수 n" 상태가 됩니다.
4. 창 닫기 = 트레이로 최소화. 완전히 종료하려면 트레이 아이콘을 우클릭 → "모니터링 종료"를 선택하세요.

### 방법 B: 명령줄에서 수동 컴파일

```bat
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ ^
  /win32icon:ace-monitor.ico /out:ACE-Disk-Monitor.exe ^
  /reference:System.Management.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  ace-monitor.cs
```

(`csc.exe`는 Windows에 기본 포함된 .NET Framework 4.x의 C# 컴파일러로, `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\`에 있습니다.)

### 아이콘 다시 생성(선택 사항)

```bat
python make-icon.py
```

순수 Python 표준 라이브러리 구현으로, 다중 크기 `ace-monitor.ico`(16/32/48/64/128/256)를 출력하며 PIL이 필요하지 않습니다.

## 경고 규칙 및 임계값

임계값은 현재 `ace-monitor.cs`의 `MainForm` 필드에 작성되어 있습니다(설정 화면/구성 파일 없음). 수정한 뒤 다시 컴파일하면 됩니다.

| 필드 | 기본값 | 설명 |
|---|---:|---|
| `Interval` | 1.0 | 샘플링 간격(초) |
| `WriteMBps` | 10.0 | 지속 쓰기 임계값(MB/s, 모든 ACE 프로세스 합계) |
| `WriteSustain` | 3 | 지속 쓰기가 연속으로 도달해야 하는 초 수 |
| `SpikeMBps` | 60.0 | 급증 쓰기 임계값(단일 프로세스, MB/s) |
| `TotalGB` | 50.0 | 한 세션 누적 쓰기 경고 임계값(GB) |
| `Adaptive` | true | 적응형 기준선 사용 여부 |
| `BaselineSec` | 60 | 세션 시작 후 조용한 샘플을 수집하는 초 수 |
| `UpdateAdaptive`의 계수 | 2.5σ | 유효 임계값 = `max(기본 임계값, 평균 + 2.5×표준편차)`, 최소 20개 샘플 |
| `ReadMBps` / `ReadSustain` | 15.0 / 3 | 읽기 관련 임계값(v2에서는 더 이상 경고에 참여하지 않으며, 필드와 표시만 유지) |
| `ReadIOPS` / `IopsSustain` | 1000 / 3 | 읽기 IOPS 임계값(위와 동일, 경고에 참여하지 않음) |
| `MetaIOPS` / `MetaSustain` | 2000 / 3 | 메타데이터 작업 임계값(위와 동일, 경고에 참여하지 않음) |
| `ScanMode` | true | 유지되는 필드(위와 동일, 경고에 참여하지 않음) |

> 설명: 적응 후 급증 쓰기 임계값은 `max(60, 3 × 유효 지속 읽기 임계값)`을 사용합니다. 실제로 경고를 발생시키는 것은 "지속 쓰기 / 급증 쓰기 / 누적 쓰기"뿐입니다.

## 디렉터리 구조

```
ace-monitor.cs        메인 프로그램 소스(C# WinForms, 단일 파일, v2: 쓰기에 대해서만 경고)
build-exe.cmd         원클릭 컴파일 스크립트(시스템 기본 .NET Framework 4.x의 csc.exe를 호출하여 ACE-Disk-Monitor.exe 출력)
ace-monitor.ico       프로그램 아이콘
make-icon.py          순수 표준 라이브러리로 아이콘 생성(Python 3)
legacy/               초기 PowerShell 버전(v1, 읽기/스캔 관련 경고 포함, 참고용으로 유지)
  ace-monitor-ui.ps1      PowerShell + WinForms GUI 버전
  ace-monitor-ui.cmd      GUI 버전 실행(콘솔 창 있음)
  ace-disk-monitor.ps1    PowerShell 콘솔 버전(파라미터가 가장 풍부함: 자체 점검 / 타이머 / 로그 / System 모니터링)
  ace-disk-monitor.cmd    실행 스크립트(실제로는 ace-monitor-ui.ps1을 호출)
```

## Legacy PowerShell 버전(legacy/)

v1은 순수 PowerShell 5.1 구현으로 컴파일이 필요 없으며, 열어 바로 수정할 수 있습니다:

- 샘플링에 WMI `Win32_Process`를 사용합니다(라운드당 약 50 ms). 커널 고속 조회 경로는 없습니다.
- **경고에 읽기 관련 항목이 포함됩니다**: 지속 읽기(≥15 MB/s × 3), 급증 읽기(단일 프로세스 ≥60 MB/s), 읽기 IOPS(≥1000 × 3), 스캔(지속 읽기 + 메타데이터 ≥2000회/초 × 3, `-ScanMode`), 누적 **읽기**(`-TotalGB`, 기본 4 GB) 등.

### GUI 버전

`legacy\ace-monitor-ui.cmd`(또는 `legacy\ace-disk-monitor.cmd`)를 두 번 클릭하세요. 화면은 v2와 비슷하지만 임계값 문구는 읽기/쓰기/스캔 전체 세트입니다.

### 콘솔 버전

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -Quiet -WriteMBps 5 -TotalGB 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\legacy\ace-disk-monitor.ps1 -SelfTest
```

자주 쓰는 파라미터(전체 설명은 스크립트 상단의 `.PARAMETER` 주석 참조):

| 파라미터 | 기본값 | 설명 |
|---|---|---|
| `-Interval` | 1.0 | 샘플링 간격(초) |
| `-ReadMBps` / `-ReadSustain` | 15 / 3 | 지속 읽기 임계값(MB/s)과 연속 샘플 수 |
| `-SpikeMBps` | 60 | 단일 프로세스 급증 읽기 임계값(MB/s) |
| `-WriteMBps` / `-WriteSustain` | 10 / 3 | 지속 쓰기 임계값(MB/s)과 연속 샘플 수 |
| `-ReadIOPS` / `-IopsSustain` | 1000 / 3 | 읽기 IOPS 임계값 |
| `-TotalGB` | 4 | 한 세션 누적 **읽기** 경고 임계값(GB) |
| `-MetaIOPS` / `-MetaSustain` | 2000 / 3 | 메타데이터 작업 임계값(스캔 판정용) |
| `-ScanMode` | true | 스캔 판정에는 지속 읽기와 메타데이터 임계값을 동시에 충족해야 함 |
| `-Adaptive` / `-BaselineSec` / `-AdaptiveFactor` | true / 15 / 3.0 | 적응형 기준선: 세션 시작 후 N초 동안의 조용한 샘플(읽기/쓰기 < 3 MB/s)로 `평균 + 계수×표준편차` 계산 |
| `-CooldownSec` | 12 | 경고 배너와 알림음의 반복 간격(초) |
| `-DurationSec` | 0 | N초 실행 후 자동 종료(0 = 계속 실행) |
| `-SystemMBps` / `-SystemSustain` | 0 / 5 | 선택 사항: `System`(PID 4)의 I/O도 함께 모니터링(>0일 때 활성화) |
| `-LogDir` | `.\ace-monitor-logs` | 로그 디렉터리(`ace-monitor-events.log`, `ace-monitor-samples.csv`) |
| `-NamePattern` / `-PathPattern` | 스크립트 참조 | ACE 프로세스 식별 정규식 |
| `-NoBeep` / `-NoColor` / `-Quiet` | — | 음소거 / 색상 없음 / 이벤트와 경고만 출력 |
| `-SelfTest` / `-SelfTestScan` | — | 자체 점검 모드: 스크립트 자신만 보고 읽기/쓰기/열거 부하를 만들어 경고 경로를 검증하는 용도로, 일상 모니터링용이 아님 |

> 주의: legacy 스크립트에서 "누적 경고"는 **누적 읽기**를 집계하며, v2의 "누적 쓰기"와 다릅니다.

## 주의 사항 / 알려진 제한

1. **ACE 프로세스의 사용자 모드 I/O만 집계합니다**: 프로세스 이름/경로가 일치하지 않는 프로세스는 포함되지 않습니다(ACE가 이름을 바꾸면 누락됩니다). 커널 드라이버나 `System`(PID 4)이 대신 수행하는 디스크 I/O는 C# 버전에서 **볼 수 없습니다**(legacy 콘솔 버전에서는 `-SystemMBps`로 System을 함께 관찰할 수 있지만 대략적인 수준입니다).
2. **`OtherOperationCount`는 "메타데이터 작업"의 근사일 뿐입니다**: FSCTL, 장치 제어, 파이프 등 읽기/쓰기가 아닌 모든 작업을 포함하므로 상대적인 참고로만 사용할 수 있습니다. v2에서는 더 이상 경고에 참여하지 않습니다.
3. **커널 고속 조회는 x64 구조체 오프셋에 의존합니다**(`SYSTEM_PROCESS_INFORMATION`: 0x38 / 0x50 / 0xD0 등). 프로그램은 시작 시 자체 점검을 수행합니다. 향후 Windows 버전에서 레이아웃이 바뀌면 자동으로 WMI로 폴백하며(화면의 "데이터 소스"에 표시됨) 충돌하지 않지만, 이때 샘플링 비용은 더 높아집니다.
4. **샘플링 간격이 비정상적일 때**(> 3×Interval, 예: 시스템 절전/멈춤) 해당 샘플을 버리고 기준선을 다시 구축하여, 긴 간격의 바이트 차이를 순간적인 고속도로 계산하지 않도록 합니다.
5. **닫기 ≠ 종료**: 창의 ×를 누르면 트레이로 숨겨질 뿐입니다. 종료하려면 트레이 우클릭 메뉴를 사용하세요. 프로그램은 단일 인스턴스입니다.
6. **서명되지 않은 exe 알림**: 처음 실행할 때 SmartScreen이나 백신 프로그램의 오탐이 발생할 수 있습니다(프로그램이 프로세스 I/O 카운터를 읽고 HKCU의 Run 키에 기록하기 때문입니다). 먼저 소스를 확인한 뒤 `build-exe.cmd`로 직접 컴파일하는 것을 권장합니다. 저장소의 기본 `.gitignore`는 컴파일 산출물 exe를 무시합니다.
7. **임계값이 소스에 하드코딩되어 있습니다**: v2에는 설정 화면/구성 파일이 없으므로, 임계값을 변경하려면 `ace-monitor.cs`를 수정한 뒤 다시 컴파일해야 합니다.
8. **로그는 자동으로 정리되지 않습니다**: `%LOCALAPPDATA%\AceDiskMonitor\log\`에 있으며 날짜별로 파일이 하나씩 생기므로, 정기적으로 직접 삭제해야 합니다.
9. **Windows 전용**: macOS / Linux는 지원하지 않습니다.
10. **`build-exe.cmd`는 순수 ASCII 스크립트입니다**(코드 페이지가 다른 cmd에서 깨지는 것을 방지). 출력 파일 이름은 `ACE-Disk-Monitor.exe`이며 필요에 따라 이름을 바꿀 수 있습니다. legacy의 `ace-monitor-ui.ps1`은 UTF-8 with BOM입니다(PowerShell 5.1이 중국어를 인식하는 데 필요).
11. **준수 관련 알림**: GitHub에 공개할 때는 프로젝트를 "디스크 I/O 관찰/SSD 쓰기 수명 진단" 도구로 위치시키는 데 유의하고, "우회, 크랙, 은폐, 안티치트 대항" 같은 표현이 나오지 않도록 하세요. 게임 파일, 드라이버, 리버스 엔지니어링 자료를 제출하지 마세요.

## 2차 개발 팁

- 다른 프로그램을 모니터링하려면: `AceProcessSampler`의 `NameRe` / `PathRe` 정규식을 수정하거나, `ExtraKeywords` 문자열 배열에 키워드를 추가하세요(현재 화면에는 노출되어 있지 않습니다).
- 경고 로직/임계값/UI를 변경하려면: `MainForm`의 필드 영역(임계값), `BuildUI()`(화면), `ProcessSample()`(판정 및 새로고침)을 보세요.
- 아이콘을 교체하려면: `make-icon.py`를 수정한 뒤 `python make-icon.py`를 실행하고 다시 컴파일하세요.

## 라이선스

[MIT](LICENSE) © 2026 Lingxiaorui
