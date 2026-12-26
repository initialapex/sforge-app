using System.Text.Json.Serialization;
using Sforge.App.Core.Theming;

namespace Sforge.App.Core.Bridge;

/// <summary>
/// A message on the WebView2 channel, both ways. On the wire it is one JSON object whose <c>type</c> names the
/// message: <c>{ "type": "init", "theme": "light", ... }</c>.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(ReadyMessage), "ready")]
[JsonDerivedType(typeof(InitMessage), "init")]
[JsonDerivedType(typeof(InitAckMessage), "init-ack")]
[JsonDerivedType(typeof(ThemeMessage), "theme")]
[JsonDerivedType(typeof(ConversationMessage), "conversation")]
[JsonDerivedType(typeof(HeaderMessage), "header")]
[JsonDerivedType(typeof(EntryMessage), "entry")]
[JsonDerivedType(typeof(FocusMessage), "focus")]
[JsonDerivedType(typeof(SendResultMessage), "send-result")]
[JsonDerivedType(typeof(ConfirmStartMessage), "confirm-start")]
[JsonDerivedType(typeof(SendMessage), "send")]
[JsonDerivedType(typeof(StopTurnMessage), "stop")]
[JsonDerivedType(typeof(AnswerMessage), "answer")]
[JsonDerivedType(typeof(DenyReasonMessage), "deny-reason")]
[JsonDerivedType(typeof(AskAnswerMessage), "ask-answer")]
[JsonDerivedType(typeof(AskPickMessage), "ask-pick")]
[JsonDerivedType(typeof(AskUndoMessage), "ask-undo")]
[JsonDerivedType(typeof(AskSendNowMessage), "ask-send-now")]
[JsonDerivedType(typeof(AskHoldMessage), "ask-hold")]
[JsonDerivedType(typeof(AskLeftMessage), "ask-left")]
[JsonDerivedType(typeof(OpenLinkMessage), "open-link")]
[JsonDerivedType(typeof(CopyMessage), "copy")]
[JsonDerivedType(typeof(CopyResultMessage), "copy-result")]
[JsonDerivedType(typeof(DraftMessage), "draft")]
[JsonDerivedType(typeof(RetryMessage), "retry")]
[JsonDerivedType(typeof(DismissFailureMessage), "dismiss-failure")]
[JsonDerivedType(typeof(DismissPermissionMessage), "dismiss-permission")]
[JsonDerivedType(typeof(NewChatMessage), "new-chat")]
[JsonDerivedType(typeof(OpenWorkspaceMessage), "open-workspace")]
[JsonDerivedType(typeof(PermissionModeMessage), "permission-mode")]
[JsonDerivedType(typeof(PermissionModeRetryMessage), "permission-mode-retry")]
public abstract record BridgeMessage;

/// <summary>Page to app: the page is loaded and waits for <see cref="InitMessage"/>.</summary>
public sealed record ReadyMessage : BridgeMessage;

/// <summary>App to page: the theme, the locale tag, and the string table in that locale.</summary>
public sealed record InitMessage(AppTheme Theme, string Locale, IReadOnlyDictionary<string, string> Strings) : BridgeMessage;

/// <summary>Page to app: what the page applied from <see cref="InitMessage"/>.</summary>
public sealed record InitAckMessage(AppTheme Theme, string Locale, int StringCount) : BridgeMessage;

/// <summary>App to page: the theme changed.</summary>
public sealed record ThemeMessage(AppTheme Theme) : BridgeMessage;
