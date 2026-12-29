# Copy buttons of the conversation

Each text block of a conversation, beside the workspace list and on the 對話 page, has a copy button that always shows, in a column of
its own beside the text. The page sends `copy` with an id and the original text; C# writes it through
`IClipboardService` and answers `copy-result` with the id. The page cannot do it alone: `navigator.clipboard.writeText`
resolves also when Windows refused the write.

| Block | `data-id` | Name (aria-label, title) | Copies |
|---|---|---|---|
| Agent's code block, n-th of the entry from 1 | `code-copy-<entry>-<n>` | 複製程式碼 | the code without the line break at its end |
| Tool line | `tool-copy-<entry>` | 複製指令 (Bash, PowerShell), otherwise 複製參數 | the argument without the tool's name |
| Tool output, once opened | `tool-output-copy-<entry>` | 複製輸出; 複製輸出的最後 200 行 when the app kept only those | what the output shows |
| Output of a background command ([stage.md](stage.md)) | `output-copy-<entry>` | as the tool output | what the output shows |
| Permission card | `perm-copy-<request>` | as the tool line | what the card shows: the command, or another tool's input as JSON |
| Own message | `me-copy-<entry>` | 複製訊息; a long one 複製整則訊息（N 字） | the whole message, also while collapsed |
| Failure card's output | `failure-copy-<entry>` | 複製錯誤輸出 | the output |

A block without a text has its button in the DOM, hidden: check visibility, not existence.

After the click the button is aria-disabled until the answer. Copied: a check mark for 2 s and `copy-status` beside the
button (已複製…); scrolling takes the text away, not the mark. Refused: after about 1.1 s `copy-error` under the block with
`clipboard.failed`, at most one in the page, until the next copy. `copy-status` (role=status) says both to a screen reader.

## Cases

### chat-copy.write, chat-copy.refused, chat-copy.tool-argument, chat-copy.output-truncated  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (ChatCopyTests, SessionHistoryTests).

### chat-copy.blocks  [agent]
- Preconditions: a prepared history with a one-line and a longer code block, Bash with output, Read, an output of more than
  200 lines, a failure with output, a tool without argument. Save the developer's clipboard first and restore it after
  ([clipboard.md](clipboard.md)).
- Steps:
  1. Click each block's button, the tool line's while it is closed -> the clipboard has the original text, white space
     included; the check mark and the text show for 2 s.
  2. Read and the long output -> 複製參數 and 複製輸出的最後 200 行.
  3. A tool without argument or output, a failure of one line -> no visible button.
- Evidence: clipboard read-backs, DOM values, screenshots; beside the workspace list and on the 對話 page.

### chat-copy.own-message  [agent]
- Steps:
  1. A short message -> copied whole.
  2. A collapsed long one -> copied whole, name and result say 整則訊息（N 字）, it stays collapsed.

### chat-copy.permission-card  [agent]
- Steps:
  1. `perm-copy-<request>` of a waiting Bash card -> the whole command; the card still waits, no answer was sent.
  2. Give the card the focus through the page's focus message -> it does not go to `perm-copy-<request>`.

### chat-copy.refused-live  [agent]
- Steps:
  1. `hold-clipboard.ps1`, click a copy button -> pending, then `copy-error` under the block; never 已複製; the sequence
     number is unchanged.
  2. After `RELEASED` click again -> `copy-error` goes, 已複製指令, the text on the clipboard.

### chat-copy.keyboard  [agent]
- Steps:
  1. Tab from the conversation -> each button has a visible outline and its name.
  2. Enter, then Space -> copied twice, the focus stays, a tool line does not open or close.

### chat-copy.growing-answer  [agent]
- Steps:
  1. Select text in a finished code block, scroll it sideways, let the answer grow -> selection and scroll stay, one
     button per block.

### chat-copy.layout  [agent]
- Steps:
  1. Beside the workspace list at window width 800 and on the 對話 page, light and dark -> no button over text.
  2. Default, hover, focus, pending, copied, refused -> each looks different; nothing moves when copied.

## Gotchas
- After focus was set through UI Automation, a Chinese input method can take the Space key (`key=Process`) from every
  button of the page. Set the focus with a real click and Tab on a freshly started app.
- A permission card and a growing answer need an agent: a stand-in `claude.exe` first on PATH drives them without cost.
