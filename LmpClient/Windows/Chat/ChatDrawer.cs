using LmpClient.Localization;
using LmpClient.Systems.Chat;
using LmpClient.Systems.PlayerColorSys;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Windows.Chat
{
    public partial class ChatWindow
    {
        private static string _chatInputText = string.Empty;

        protected override void DrawWindowContent(int windowId)
        {
            var pressedEnter = Event.current.type == EventType.KeyDown && !Event.current.shift && Event.current.character == '\n';
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);

            DrawChatMessageBox();
            DrawTextInput(pressedEnter);
            GUILayout.Space(5);
            GUILayout.EndVertical();
        }

        private static void DrawChatMessageBox()
        {
            _chatScrollPos = GUILayout.BeginScrollView(_chatScrollPos);
            GUILayout.BeginVertical();
            GUILayout.FlexibleSpace();

            // FORK: R4-40 (r4) -- the name in the player's colour, lifted to a readable brightness, and the message in
            // the window's own text colour (upstream: the whole line in the player's colour; a purple player's lines
            // could not be read against the dark window)
            foreach (var chatMsg in ChatSystem.Singleton.ChatMessages)
            {
                GUILayout.Label(ChatLine(chatMsg), _playerNameStyle);
            }

            GUILayout.EndVertical();
            GUILayout.EndScrollView();
        }

        /// <summary>Lowest brightness (relative luminance, 0..1) of a name drawn on the chat window</summary>
        private const float MinNameLuminance = 0.55f;

        private static readonly Dictionary<Tuple<string, string, string>, KeyValuePair<Color, string>> ChatLines =
            new Dictionary<Tuple<string, string, string>, KeyValuePair<Color, string>>();

        /// <summary>
        /// One message as rich text: "name: text", the name bold in the player's colour made light enough to read, the
        /// text in the label's colour. Kept per message (redrawn only when the player's colour changes).
        /// </summary>
        private static string ChatLine(Tuple<string, string, string> chatMsg)
        {
            var color = PlayerColorSystem.Singleton.GetPlayerColor(chatMsg.Item1);
            if (ChatLines.TryGetValue(chatMsg, out var cached) && cached.Key == color) return cached.Value;

            if (ChatLines.Count > 4 * Math.Max(ChatSystem.Singleton.ChatMessages.Count, 25)) ChatLines.Clear();
            var line = $"<b><color=#{ColorUtility.ToHtmlStringRGB(Readable(color))}>{NoTags(chatMsg.Item1)}</color></b>: {NoTags(chatMsg.Item2)}";
            ChatLines[chatMsg] = new KeyValuePair<Color, string>(color, line);
            return line;
        }

        /// <summary>The colour blended toward white just enough to reach <see cref="MinNameLuminance"/></summary>
        private static Color Readable(Color color)
        {
            var luminance = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
            if (luminance >= MinNameLuminance) return color;
            return Color.Lerp(color, Color.white, (MinNameLuminance - luminance) / (1f - luminance));
        }

        /// <summary>A player's words shown as written: a '&lt;' cannot open a rich-text tag (a zero-width space follows it)</summary>
        private static string NoTags(string text) => string.IsNullOrEmpty(text) ? string.Empty : text.Replace("<", "<\u200B");

        private static void DrawTextInput(bool pressedEnter)
        {
            GUILayout.BeginHorizontal();

            if (pressedEnter || GUILayout.Button(LocalizationContainer.ChatWindowText.Send, GUILayout.Width(WindowWidth * .25f)))
            {
                if (!string.IsNullOrEmpty(_chatInputText))
                {
                    ChatSystem.Singleton.MessageSender.SendChatMsg(_chatInputText.Trim('\n'));
                }

                _chatInputText = string.Empty;
            }
            else
            {
                _chatInputText = GUILayout.TextArea(_chatInputText);
            }

            GUILayout.EndHorizontal();
        }
    }
}