# The message box

One control (`MessageBoxView`, `MessageBoxViewModel`) takes every message: beside the workspace list, on the 對話 page, in the
new-chat prompt, and as the box of the start page. It is WPF; the web page shows only the conversation. Its text,
attachments and marks are kept per conversation until the app ends.

- Ctrl+Enter sends, Enter is a new line. Home, End, Page Up, Page Down and the arrows stay in the text
  ([textkeys.md](textkeys.md)). Under a conversation it grows to half of the height of its area, then scrolls.
- Ctrl+V with a picture or with files copied in File Explorer adds a card per item above the text; the same path is added
  once. Text beside a picture on the clipboard pastes the text only. A picture is saved in `<data folder>\attachments`, and
  with the send copied to `<data folder>\sessions\<session id>\attachments`; copied files stay where they are. Pictures of
  drafts are cleared at the next start, those of a chat go with it.
- Delete, Backspace or × removes a card; from five on a count and 全部移除 show. Shift+Tab in the text goes to the last card.
- A card whose file is gone stops the send and is marked; 移除並送出 sends the rest. Attachments alone can be sent in a chat,
  not from the start page.
- `@` that is typed (not pasted, not after a letter or digit) opens a list of files: tracked and new ones, not ignored ones,
  and folders behind files of the same rank. In a group every repository is searched in the developer's own folder,
  a workspace's own in its worktree; `@<repository>:` searches one. Enter marks, Tab goes into a folder, Esc closes the list.
- claude gets a picture as an image block with the line `[image: <full path>]`, a file as `@"<full path>"`, a mark as
  `@"<relative path>"` in the agent's repository and `@"<full path>"` elsewhere.
- A sent message shows small pictures, file chips and the short marks. A click on a picture opens it in its default program,
  on a chip or a mark shows it in File Explorer; nothing is run. A picture that is gone reads 圖片已不在.

While a turn of the workspace's lead runs or waits, 停止 (`chat-stop`) stands beside 送出; it interrupts the turn and gives the focus back to
the text. While the conversation of another agent shows, a line stands in the place of the box ([stage.md](stage.md)).

## AutomationIds

| AutomationId | What it is |
|---|---|
| `ChatMessagePanel`, `chat-composer`, `chat-send`, `ChatMessageHint` | The box of a conversation or a new chat, its button and hint; on the start page `NewTaskPanel`, `NewTaskBox`, `NewTaskStart` ([home.md](home.md)) |
| `chat-stop` | 停止, only in a workspace's conversation beside the list; elsewhere the page's head has it ([conversation.md](conversation.md)) |
| `chat-new-title`, `chat-new-intro` | 要做什麼？ of a new chat; the web page is hidden meanwhile |
| `chat-warning`, `chat-confirm`, `chat-confirm-yes`, `chat-confirm-no` | Another agent works in the workspace: the warning and the question before a second one |
| `chat-mode`, `chat-mode-menu`, `chat-mode-<mode>`, `chat-mode-error`, `chat-mode-retry` | The permission mode ([permission-mode.md](permission-mode.md)) |
| `AttachmentList`, `AttachmentCard-<n>`, `AttachmentRemoveButton-<n>` | The cards, from 1 |
| `AttachmentCountText`, `AttachmentRemoveAllButton` | From five cards on |
| `AttachmentError`, `AttachmentRemoveMissingButton` | Why nothing was pasted, or what is gone, with 移除並送出 |
| `MentionPopup`, `MentionList`, `MentionItem-<n>`, `MentionCountText` | The list of files |
| `MentionEmptyText`, `MentionLoadingText`, `MentionRepoErrorText` | Nothing found, still reading, a repository that cannot be read |
| `MentionError`, `MentionSendAnywayButton` | A marked file is gone, with 仍要送出 |
| `MessageSendError` | Why a message was not sent |

In the page: `me-attachment-<entry>-<n>` and `me-mention-<entry>-<n>`.

## Cases

### message-box.shared, message-box.behavior-kept, attachments.paste, attachments.edit, attachments.send, attachments.files-kept, mention.search, mention.group, mention.pick, mention.send  [auto]
- `dotnet test -c Release --filter "AC=<case id>"` (MessageBoxPlacesTests, MessageBoxBehaviorTests, AttachmentBoxTests,
  MentionBoxTests, AttachmentStoreTests, ClaudeSessionAttachmentTests, MentionSearchTests, MentionGroupTests, MentionTextTests).

### message-box.live  [agent]
- Preconditions: a real claude as [conversation.md](conversation.md) says; a wide and a narrow window, light and dark.
- Steps:
  1. In the three places type with real keys, Tab through, Ctrl+Enter -> the focus goes text, permission button, 送出 (the start
     page's button is for the mouse only); Home and End stay in the text.
  2. Type many lines under a conversation that is long enough to scroll and stands at its end -> the box grows, then scrolls;
     the conversation is still at its end.
  3. A new chat, then `chat-mode` -> title, box and menu are whole; no web page covers them.
- Evidence: captures of the screen, UI trees.

### attachments.live  [agent]
- Preconditions: as message-box.live, permission mode 手動確認. Save the developer's clipboard first and put it back at the end.
- Steps:
  1. Paste a picture above 1 MB with a drawn text, ask for the text -> the agent says it, without a permission card.
  2. The same with a small text file outside the repository.
  3. The same with a JPEG, a GIF and a WebP file.
  4. The sent messages have a small picture or a name; a click opens the picture, or shows the file in File Explorer.
  5. Close the app, start it with the same data folder -> the pictures still show, and the agent can answer about them.
- Evidence: captures, DOM dumps, `events.jsonl` of the session.

### attachments.snip  [manual]
- The developer takes a picture with Win+Shift+S and pastes it, then copies files in File Explorer and pastes them -> the right
  cards, and the message can be sent.

### mention.live  [agent]
- Preconditions: a real claude, a throwaway group with a file that is not committed in two of its repositories.
- Steps:
  1. With real keys type `@`, mark a file of the own repository and one of another, ask for their contents -> the agent says both.
  2. Open the list in the three places, wide and narrow -> it stands whole above the page; the selected row is in sight.
  3. Click a mark in the sent message -> File Explorer shows the file.
- Evidence: captures of the screen, UI trees, `events.jsonl` of the session.

### mention.ime  [manual]
- With a Chinese input method the developer types 請看, `@` and a Chinese file name, and takes the characters with Enter -> no file
  is marked while characters are chosen; the search starts when they are in the text.

## Gotchas
- `sforge ui type` sets the text without keys, so it never opens the list of files: use
  [scripts/send-keys.ps1](../scripts/send-keys.ps1).
- The list and the menu are popups, windows of their own: a capture of the main window alone does not show them.
