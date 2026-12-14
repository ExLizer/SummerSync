using System;
using System.Collections.Generic;
using HutongGames.PlayMaker;
using MSCLoader;
using SummerSync.Core.Logging;
using SummerSync.Core.Net;
using SummerSync.Core.Players;
using SummerSync.Core.Ui;
using SummerSync.Unity.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SummerSync.Unity.Players
{
    /// <summary>
    /// The text chat on screen, at the left above the middle of the bottom: the last lines, which fade after a while, and,
    /// with the chat key (Y unless changed in the mod's keys), a line to type in. Enter sends it, Escape closes it. While it
    /// is open the game does not see the keyboard (<see cref="ChatInput"/>). In the main menu as in the world, whenever
    /// there is a session. Players coming and going show as lines too.
    /// </summary>
    internal sealed class ChatBox
    {
        /// <summary>The chat key until a player changes it in the mod's keys: the game does not use Y (docs/GAME_NOTES.md).</summary>
        public const KeyCode DefaultKey = KeyCode.Y;

        private const string ControlName = "SummerSyncChat";

        // A line that starts so opens the bug report instead of being said.
        private const string ReportPrefix = "/report";
        private const float ShownSeconds = 14f;
        private const float FadeSeconds = 2f;
        private const int ShownLines = 8;
        private const int OpenLines = 14;
        private const int KeptLines = 60;

        private static readonly Color[] PlayerColors =
        {
            new Color(1f, 0.82f, 0.35f), new Color(0.45f, 0.85f, 1f), new Color(0.55f, 0.95f, 0.5f), new Color(1f, 0.6f, 0.45f),
            new Color(0.85f, 0.6f, 1f), new Color(1f, 0.95f, 0.6f),
        };

        private static readonly Color NoticeColor = new Color(0.78f, 0.8f, 0.82f);
        private static readonly Color Shade = new Color(0f, 0f, 0f, 0.55f);

        // Static: what was said stays on screen when MSCLoader makes the mod again on the way to the main menu.
        private static readonly List<Entry> history = new List<Entry>();

        private readonly Logger log;
        private readonly NetworkManager manager;
        private readonly List<ChatLine> arrived = new List<ChatLine>();
        private string typed = string.Empty;
        private int openedFrame = -10;
        private int closedFrame = -10;
        private bool releaseFocus;

        public ChatBox(Logger log, NetworkManager manager)
        {
            this.log = log;
            this.manager = manager;
            ChatInput.Install(log);
        }

        public bool IsOpen { get; private set; }

        /// <summary>What "/report [text]" in the chat does: opens the bug report's window with that text.</summary>
        public static Action<string> ReportCommand { get; set; }

        /// <summary>
        /// Call every frame. <paramref name="busy"/>: a window of the mod's is open, which keeps the chat closed.
        /// </summary>
        public void Update(bool busy)
        {
            ChatReplication chat = manager.Chat;
            if (chat != null)
            {
                arrived.Clear();
                chat.Take(arrived);
                for (int i = 0; i < arrived.Count; i++)
                {
                    Add(Describe(arrived[i]), arrived[i].Kind == ChatLineKind.Said ? ColorOf(arrived[i].PlayerId) : NoticeColor);
                }
            }

            bool connected = chat != null && manager.Session != null && manager.Session.State == SessionState.Connected;
            if (IsOpen && (!connected || busy))
            {
                Close();
            }
            else if (!IsOpen && connected && !busy && ChatInput.Ready && KeyDown() && !GameTypes())
            {
                Open();
            }

            // Held through the frame it closes in, whose Escape or Enter the game would otherwise see.
            ChatInput.Holding = IsOpen || Time.frameCount <= closedFrame + 1;
        }

        /// <summary>
        /// The "ss chat" console command: how the chat is; with a text, says it as if typed; "open", opens the line to type
        /// in as the key does (test aids).
        /// </summary>
        public string Command(string text)
        {
            ChatReplication chat = manager.Chat;
            if (string.IsNullOrEmpty(text))
            {
                return "Chat: " + (chat == null ? "no session" : chat.Said + " line(s) written here, " + chat.Heard + " heard, " + chat.Dropped + " dropped as too fast")
                    + "; " + (ChatInput.Ready ? "the keyboard is held while typing" : "it cannot be typed in (see the log)") + "; " + history.Count + " line(s) on screen; key " + Key()
                    + (IsOpen ? "; open" : string.Empty) + (ChatInput.Holding ? "; the game's keyboard is held" : string.Empty) + ".";
            }

            if (chat == null || manager.Session == null || manager.Session.State != SessionState.Connected)
            {
                return "There is no session to write to.";
            }

            if (OpensReport(text))
            {
                return "Chat: the bug report's window is open.";
            }

            if (string.Equals(text, "open", StringComparison.OrdinalIgnoreCase))
            {
                if (!ChatInput.Ready)
                {
                    return "The chat cannot be typed in here (see the log).";
                }

                Open();
                return "Chat: open; Enter sends, Escape closes.";
            }

            ChatSayResult result = chat.Say(text);
            return "Chat: " + result + ".";
        }

        private void Open()
        {
            IsOpen = true;
            typed = string.Empty;
            openedFrame = Time.frameCount;
            ChatInput.Holding = true;
        }

        public void OnGUI()
        {
            if (releaseFocus)
            {
                releaseFocus = false;
                GUIUtility.keyboardControl = 0;
            }

            if (history.Count == 0 && !IsOpen)
            {
                return;
            }

            // The kit's (drawn with it begun): each line in the subtitles' letters (small), shadowed, on a strip of the top left's
            // black, fading out when the chat is closed; the line to write in is the kit's field after "Say:".
            float now = Time.realtimeSinceStartup;
            float width = Mathf.Min(Screen.width * 0.42f, Ui.Ui.U(700f));
            float left = Mathf.Round(Screen.width * 0.012f) + Ui.Ui.U(4f);
            float bottom = Mathf.Round(Screen.height * 0.74f);
            int px = Ui.Ui.Px(UiRole.Small);
            float pad = Ui.Ui.U(6f);
            float gap = Ui.Ui.U(2f);
            float inputHeight = Ui.Ui.RowOf(UiRole.Body) + pad;
            if (IsOpen)
            {
                HandleKeys();
            }

            // The lines, newest at the bottom, upwards from the line to type in.
            float y = bottom - (IsOpen ? inputHeight + (2f * gap) : 0f);
            int shown = 0;
            int limit = IsOpen ? OpenLines : ShownLines;
            for (int i = history.Count - 1; i >= 0 && shown < limit; i--)
            {
                Entry entry = history[i];
                float age = now - entry.At;
                float alpha = IsOpen ? 1f : Mathf.Clamp01((ShownSeconds - age) / FadeSeconds);
                if (alpha <= 0f)
                {
                    break;
                }

                float height = Ui.Ui.ParagraphHeight(entry.Laid, UiFace.Body, px, width - (2f * pad));
                y -= height + gap;
                Color before = GUI.color;
                GUI.color = new Color(before.r, before.g, before.b, before.a * alpha);
                Ui.Ui.Fill(new Rect(left, y, width, height + gap), Shade);
                Ui.Ui.Paragraph(new Rect(left + pad, y + Mathf.Round(gap * 0.5f), width - (2f * pad), height), entry.Laid, UiFace.Body, px, entry.Color, TextAnchor.UpperLeft, true);
                GUI.color = before;
                shown++;
            }

            if (!IsOpen)
            {
                return;
            }

            var box = new Rect(left, bottom - inputHeight, width, inputHeight);
            Ui.Ui.HudBox(box);
            UiText say = Ui.Ui.Of(Texts.Pick("Say:", "Decir:"));
            int bodyPx = Ui.Ui.Px(UiRole.Body);
            float labelWidth = Ui.Ui.Measure(say, UiFace.Body, bodyPx).x + Ui.Ui.U(8f);
            Ui.Ui.Label(new Rect(box.x + pad, box.y, labelWidth, box.height), say, UiFace.Body, bodyPx, PlayerColors[0], TextAnchor.MiddleLeft, true);
            float inset = Mathf.Round(pad * 0.5f);
            GUI.SetNextControlName(ControlName);
            typed = Ui.Ui.Field(new Rect(box.x + pad + labelWidth, box.y + inset, box.width - labelWidth - (2f * pad), box.height - (2f * inset)), typed ?? string.Empty, ChatReplication.MaxCharacters);
            GUI.FocusControl(ControlName);
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            typed = string.Empty;
            closedFrame = Time.frameCount;

            // Given back in OnGUI, where the text field had it.
            releaseFocus = true;
        }

        private void HandleKeys()
        {
            Event current = Event.current;
            if (current.type != EventType.KeyDown)
            {
                return;
            }

            // The key that opened it, and the letter it types, which may come a frame later.
            if (Time.frameCount <= openedFrame + 1 && typed.Length == 0 && (current.keyCode == Key() || current.character != '\0'))
            {
                current.Use();
                return;
            }

            if (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter)
            {
                current.Use();
                Send();
            }
            else if (current.character == '\n')
            {
                // The line break that comes with Enter.
                current.Use();
            }
            else if (current.keyCode == KeyCode.Escape)
            {
                current.Use();
                Close();
            }
        }

        private void Send()
        {
            string text = typed;

            if (OpensReport(text))
            {
                return;
            }

            ChatReplication chat = manager.Chat;
            ChatSayResult result = chat == null ? ChatSayResult.NotConnected : chat.Say(text);
            if (result == ChatSayResult.TooFast)
            {
                // Kept, to send again in a moment.
                Add(Texts.Pick("Slow down: too many lines at once.", "Más despacio: demasiadas líneas seguidas."), NoticeColor);
                return;
            }

            Close();
        }

        // "/report what happened": the bug report's window, with that text; nothing goes to the others.
        private bool OpensReport(string text)
        {
            string trimmed = (text ?? string.Empty).Trim();
            if (ReportCommand == null || !(string.Equals(trimmed, ReportPrefix, StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith(ReportPrefix + " ", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            Close();
            ReportCommand(trimmed.Substring(ReportPrefix.Length).Trim());
            return true;
        }

        /// <summary>A line of the mod's own, for this player only: shown like the lines of players coming and going.</summary>
        public static void Notice(string text, Color color)
        {
            if (!string.IsNullOrEmpty(text))
            {
                Add(text, color);
            }
        }

        private static string Describe(ChatLine line)
        {
            switch (line.Kind)
            {
                case ChatLineKind.Joined:
                    return Texts.Pick(line.Name + " joined.", line.Name + " entró.");
                case ChatLineKind.Present:
                    return Texts.Pick(line.Name + " is here.", line.Name + " está acá.");
                case ChatLineKind.Left:
                    return Texts.Pick(line.Name + " left.", line.Name + " se fue.");
                case ChatLineKind.Lost:
                    return SessionEndText.Lost(line.Name, Texts.Spanish);
                default:
                    return line.Name + ": " + line.Text;
            }
        }

        private static Color ColorOf(byte player)
        {
            return PlayerColors[player % PlayerColors.Length];
        }

        private static void Add(string text, Color color)
        {
            if (history.Count >= KeptLines)
            {
                history.RemoveAt(0);
            }

            history.Add(new Entry { Text = text, Laid = new UiText(text), Color = color, At = Time.realtimeSinceStartup });
        }

        private bool KeyDown()
        {
            SettingsKeybind key = ModRuntime.ChatKey;
            return key != null ? key.GetKeybindDown() : Input.GetKeyDown(DefaultKey);
        }

        private static KeyCode Key()
        {
            SettingsKeybind key = ModRuntime.ChatKey;
            return key != null ? key.GetKeyValue : DefaultKey;
        }

        // Somewhere else that takes typing: MSCLoader's console or settings, the game's computer, or a menu of the game.
        private bool GameTypes()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events == null ? null : events.currentSelectedGameObject;
            if (selected != null)
            {
                InputField field = selected.GetComponent<InputField>();
                if (field != null && field.isFocused)
                {
                    return true;
                }
            }

            if (Application.loadedLevelName != "GAME")
            {
                return false;
            }

            FsmBool computer = FsmVariables.GlobalVariables.FindFsmBool("PlayerComputer");
            FsmBool menu = FsmVariables.GlobalVariables.FindFsmBool("PlayerInMenu");
            return (computer != null && computer.Value) || (menu != null && menu.Value);
        }

        private sealed class Entry
        {
            public string Text;

            // The kit's text of the line, laid out once.
            public UiText Laid;

            public Color Color;

            public float At;
        }
    }
}
