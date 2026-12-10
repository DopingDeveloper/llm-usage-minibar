# LLM Usage Minibar

Windows 작업표시줄의 시계 옆에 남은 LLM 사용 한도를 표시합니다. Codex는 `X`, Claude는 `C`, Gemini는 `G`, Grok은 `T`로 표시합니다. `X5h`는 5시간, `X7d`는 주간 한도입니다. 사용량을 받은 항목만 표시하고, 같은 기간에 한도가 여러 개면 잔여율이 가장 낮은 값을 표시합니다. 계정이 여러 개면 별명으로 구분합니다. **Pin**을 누른 계정은 같은 공급자 안에서 먼저 표시됩니다. 공간이 좁으면 **+N**을 눌러 상세 창에서 나머지 계정을 볼 수 있습니다. `*`는 최근 갱신에 실패했거나 측정값이 10분 이상 지났다는 표시입니다.

## 화면 예시

예시 계정과 사용량으로 렌더링한 화면입니다.

**작업표시줄 요약 막대**

![X5h, X7d, C5h, C7d, G7d, T로 계정별 잔여율을 표시한 요약 막대](docs/minibar.png)

**클릭하면 열리는 계정별 상세 창**

![두 OpenAI 계정과 Claude, Gemini, Grok의 한도와 리셋 시각을 보여 주는 상세 창](docs/usage-details.png)

## 설치 및 실행

`LlmUsageMinibar-v0.2.5-windows-setup.exe`를 실행하면 현재 Windows 사용자에게 설치되고 시작 메뉴에 **LLM Usage Minibar**가 추가됩니다. 업그레이드할 때는 트레이에서 기존 앱을 먼저 종료합니다. 제거는 **설정 → 앱 → 설치된 앱**에서 할 수 있습니다. 제거 후에도 계정 설정과 사용량 기록은 사용자 데이터 폴더에 보관됩니다. 포터블 ZIP은 압축을 푼 뒤 EXE를 바로 실행하면 됩니다.

## 소스에서 빌드

Windows 10/11의 64비트 Windows PowerShell과 .NET Framework 4.x 컴파일러를 사용합니다. 외부 패키지 설치와 관리자 권한이 필요 없습니다.

```powershell
.\build.ps1 -Test
.\dist\LlmUsageMinibar.exe
```

설치 파일까지 빌드하려면 NSIS 3의 `makensis.exe`를 설치하거나 압축을 풀어 두고 `.\build.ps1 -Test -Installer -NsisCompiler 'C:\Tools\NSIS\makensis.exe'`를 실행합니다.

시계 옆 막대는 Windows가 표시하는 가로 작업표시줄마다 배치합니다. 보조 모니터에서 보려면 Windows 작업표시줄 설정에서 해당 화면에도 작업표시줄을 표시해야 합니다. 막대가 다른 작업표시줄 항목을 가리거나 Windows 구성이 맞지 않으면 시계 옆 트레이 아이콘의 **Clock-side minibar**를 끄고 트레이에서 상세 창을 열 수 있습니다. 자동 숨김, 배율과 Explorer 버전에 따라 막대 위치가 달라질 수 있습니다.

## 계정 연결

| 공급자 | 설정 | 갱신 |
| --- | --- | --- |
| OpenAI | Windows에 등록된 Codex 데스크톱 앱이나 PATH에 있는 Codex CLI를 자동 탐색합니다. **Add account → OpenAI**를 선택한 뒤 **Sign in** 또는 **Device code**로 로그인합니다. 필요하면 계정을 추가해 반복합니다. | 3분마다 Codex app-server에서 조회 |
| Claude | **Sign in**으로 Claude Code의 공식 로그인을 엽니다. 별도 CLI가 없으면 Claude Desktop이 내려받은 내장 실행 파일을 찾습니다. 로그인 후 **Copy setup command**로 터미널 모드의 상태줄을 연결합니다. | Claude Code 상태줄에서 새 한도 값을 보낼 때 |
| Gemini | Antigravity CLI 1.5.22 이상이 필요합니다. **Sign in**으로 Antigravity를 열어 Google 계정으로 로그인한 뒤 **Refresh**를 누릅니다. | 3분마다 `agy usage --json`에서 활성 Antigravity 계정 조회 |
| Grok | **Dashboard**에서 공식 사용량을 확인하고 **Enter usage**로 남은 비율과 선택적 리셋 시각을 입력합니다. | 수동, 마지막 입력 시각 표시 |

Gemini 항목은 Antigravity 모델 풀을 표시합니다. Grok은 이 버전에서 자동 조회를 지원하지 않습니다.

**Nickname (optional)**에는 `개인`, `업무`처럼 위젯에 표시할 별명을 적습니다. 비워 두면 기본 이름을 부여합니다. 등록한 계정의 별명은 상세 창에서 **Rename**을 눌러 수정할 수 있습니다. Codex를 찾을 수 없는 환경에서는 트레이 아이콘을 우클릭하고 **Locate Codex…**에서 공식 `codex.exe`를 선택합니다. 자동 탐색으로 돌아가려면 **Use automatic Codex detection**을 선택합니다.

## 추가 크레딧

상세 창의 **Extra credits**는 구독 한도 이후 쓸 수 있는 잔액입니다. OpenAI는 Codex가 보고하는 잔액을 자동 표시합니다. Claude, Gemini, Grok은 계정의 **Credits** 버튼에서 공식 페이지나 CLI에서 확인한 잔액과 단위를 기록할 수 있습니다. 수동 값에는 기록 시각이 표시되며 자동 갱신되지 않습니다.

## 기기 코드 로그인

OpenAI 계정의 **Device code**를 누르면 앱에 코드가 표시됩니다. **Open ChatGPT device page**에서 원하는 계정으로 로그인하고 코드를 입력합니다. 개인 계정의 보안 설정 또는 워크스페이스 관리자가 기기 코드 로그인을 허용해야 합니다. 앱은 코드를 화면에만 표시합니다. [OpenAI 기기 코드 안내](https://learn.chatgpt.com/docs/auth#login-on-headless-devices)

Claude와 Gemini의 **Sign in**은 공식 CLI를 엽니다. 위젯은 CLI의 자격 증명을 읽거나 복사하지 않습니다. Windows용 Claude Code는 로그인 정보를 사용자 프로필의 자격 증명 파일에 저장하며, Windows용 Antigravity는 Windows 자격 증명 관리자를 사용합니다. Grok은 대시보드와 수동 입력을 사용합니다. [Claude 인증](https://code.claude.com/docs/en/authentication) · [Antigravity 인증](https://antigravity.google/docs/install/)

### Claude 상태줄 연결

Claude Desktop의 **Code** 탭에서 내장 실행 파일이 내려받아진 경우 CLI를 별도로 설치할 필요는 없습니다. 내장 실행 파일을 터미널 모드로 열었을 때 Claude Desktop 로그인과 별개로 공식 로그인이 필요할 수 있습니다. 상태줄 설정을 적용한 뒤 카드의 **Open Claude Code**로 터미널 세션을 열 수 있습니다. 사용량 갱신은 위젯에 연결한 상태줄이 실행될 때 이루어집니다.

Claude Code 프로필의 `settings.json`에 아래 항목을 병합합니다. 실제 경로와 계정 ID는 **Copy setup command**에서 가져옵니다. JSON 문자열에는 따옴표와 역슬래시 이스케이프가 필요합니다. 경로에 공백이 있는 경우 실행 파일 경로의 따옴표를 유지합니다.

```json
{
  "statusLine": {
    "type": "command",
    "command": "\"C:/Tools/LlmUsageMinibar.exe\" --claude-sample YOUR_ACCOUNT_ID"
  }
}
```

기존 상태줄을 쓰고 있다면 현재 스크립트에서 같은 JSON 입력을 위젯 실행 파일의 표준 입력에도 전달하도록 연결할 수 있습니다. Claude 구독과 세션 상태에 따라 일부 한도 필드가 아예 내려오지 않을 수 있습니다.

## 개인정보 처리

- OpenAI 로그인 정보는 계정별로 Windows 자격 증명 저장소에 보관됩니다. 저장소를 사용할 수 없는 환경에서는 로그인이 중단됩니다.
- OpenAI 삭제는 해당 전용 프로필에서 공식 `codex logout`이 성공한 뒤 진행합니다. Claude와 Antigravity의 로그인은 해당 CLI에서 관리합니다. 위젯에서 연결을 해제하면 앱의 계정 항목과 저장한 한도 읽기값을 제거합니다.
- 위젯 프로세스에는 공급자 HTTP 클라이언트가 없습니다. 공급자 통신과 로그인은 사용자가 PATH에 둔 공식 CLI가 담당합니다. 공식 CLI의 자체 저장 및 네트워크 설정은 해당 공급자에서 관리합니다.
- `%LOCALAPPDATA%\LlmUsageMinibar`에 계정 별칭과 공급자, 고정 설정, 수동 크레딧 잔액, Claude·Grok 한도 스냅샷을 저장합니다. Claude의 상태줄 입력에서 사용률과 리셋 시각만 채택합니다. 전체 입력, 이메일, 경로, 토큰 응답, CLI 로그는 저장하지 않습니다.
- 앱에 원격 텔레메트리나 자동 업데이트 기능을 두지 않았습니다. 권한이 있는 사용자가 로컬 소스를 빌드할 수 있습니다.

## 참고

- [TrafficMonitor 작업표시줄 레이아웃](https://github.com/zhongyang219/TrafficMonitor/blob/master/README_en-us.md)
- [Codex Minibar 팝업 및 계정 표시](https://github.com/vertopolkaLF/codex-minibar)
- [Codex 인증과 키링](https://learn.chatgpt.com/docs/auth#credential-storage)
- [Claude Code 상태줄](https://code.claude.com/docs/en/statusline)
- [Antigravity CLI 사용량 조회](https://antigravity.google/docs/cli/commands/usage/)
- [Grok Build 한도](https://docs.grok.com/build/agents-window/help/models-and-usage/usage-limits)
