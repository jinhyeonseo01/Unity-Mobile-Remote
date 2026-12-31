using UnityEngine;
using UnityEngine.UIElements;

namespace Clerin.UnityRemoteControl.Editor
{
    internal static class RemoteControlWindowChrome
    {
        private enum InteractiveButtonKind
        {
            Action,
            Tab,
        }

        private enum InteractiveButtonState
        {
            Normal,
            Hovered,
            Pressed,
        }

        private sealed class InteractiveButtonChromeState
        {
            public InteractiveButtonKind Kind;
            public RemoteControlWindow.UiStatusTone Tone;
            public InteractiveButtonState State;
            public bool Primary;
            public bool Selected;
        }

        internal static readonly Color WindowBackground = new Color(0.14f, 0.15f, 0.17f, 1f);
        internal static readonly Color PanelBackground = new Color(0.18f, 0.19f, 0.22f, 1f);
        internal static readonly Color PanelBackgroundMuted = new Color(0.16f, 0.17f, 0.19f, 1f);
        internal static readonly Color PanelBorder = new Color(0.27f, 0.29f, 0.33f, 1f);
        internal static readonly Color TextPrimary = new Color(0.90f, 0.92f, 0.95f, 1f);
        internal static readonly Color TextSecondary = new Color(0.69f, 0.73f, 0.80f, 1f);
        internal static readonly Color Accent = new Color(0.30f, 0.56f, 0.86f, 1f);

        private static readonly Color ToneNeutralBorder = PanelBorder;
        private static readonly Color ToneNeutralText = TextPrimary;
        private static readonly Color ToneSuccessBorder = new Color(0.33f, 0.68f, 0.43f, 1f);
        private static readonly Color ToneSuccessText = new Color(0.80f, 0.95f, 0.84f, 1f);
        private static readonly Color ToneWarningBorder = new Color(0.89f, 0.61f, 0.28f, 1f);
        private static readonly Color ToneWarningText = new Color(1f, 0.90f, 0.77f, 1f);
        private static readonly Color ToneFailureBorder = new Color(0.82f, 0.43f, 0.37f, 1f);
        private static readonly Color ToneFailureText = new Color(0.98f, 0.86f, 0.82f, 1f);
        private static readonly Color ToneRunningBorder = new Color(0.44f, 0.64f, 0.88f, 1f);
        private static readonly Color ToneRunningText = new Color(0.84f, 0.92f, 1f, 1f);

        internal static Color ResolveToneBorderColor(RemoteControlWindow.UiStatusTone tone)
        {
            return tone switch
            {
                RemoteControlWindow.UiStatusTone.Success => ToneSuccessBorder,
                RemoteControlWindow.UiStatusTone.Warning => ToneWarningBorder,
                RemoteControlWindow.UiStatusTone.Failure => ToneFailureBorder,
                RemoteControlWindow.UiStatusTone.Running => ToneRunningBorder,
                _ => ToneNeutralBorder,
            };
        }

        internal static Color ResolveToneTextColor(RemoteControlWindow.UiStatusTone tone)
        {
            return tone switch
            {
                RemoteControlWindow.UiStatusTone.Success => ToneSuccessText,
                RemoteControlWindow.UiStatusTone.Warning => ToneWarningText,
                RemoteControlWindow.UiStatusTone.Failure => ToneFailureText,
                RemoteControlWindow.UiStatusTone.Running => ToneRunningText,
                _ => ToneNeutralText,
            };
        }

        internal static VisualElement CreateRoot()
        {
            var root = new VisualElement
            {
                style =
                {
                    flexGrow = 1f,
                    paddingLeft = 12f,
                    paddingRight = 12f,
                    paddingTop = 10f,
                    paddingBottom = 10f,
                    backgroundColor = new StyleColor(WindowBackground),
                },
            };

            return root;
        }

        internal static VisualElement CreateSectionCard(string title, string subtitle, out Label titleLabel, out Label subtitleLabel)
        {
            var card = new VisualElement
            {
                style =
                {
                    marginBottom = 10f,
                    paddingLeft = 12f,
                    paddingRight = 12f,
                    paddingTop = 10f,
                    paddingBottom = 10f,
                    borderLeftWidth = 1f,
                    borderRightWidth = 1f,
                    borderTopWidth = 1f,
                    borderBottomWidth = 1f,
                    borderLeftColor = PanelBorder,
                    borderRightColor = PanelBorder,
                    borderTopColor = PanelBorder,
                    borderBottomColor = PanelBorder,
                    backgroundColor = PanelBackground,
                    borderTopLeftRadius = 6f,
                    borderTopRightRadius = 6f,
                    borderBottomLeftRadius = 6f,
                    borderBottomRightRadius = 6f,
                },
            };

            titleLabel = new Label(title)
            {
                style =
                {
                    unityFontStyleAndWeight = FontStyle.Bold,
                    fontSize = 13f,
                    color = TextPrimary,
                    marginBottom = 2f,
                },
            };
            subtitleLabel = new Label(subtitle ?? string.Empty)
            {
                style =
                {
                    color = TextSecondary,
                    whiteSpace = WhiteSpace.Normal,
                    marginBottom = string.IsNullOrWhiteSpace(subtitle) ? 0f : 8f,
                },
            };
            card.Add(titleLabel);
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                card.Add(subtitleLabel);
            }

            return card;
        }

        internal static VisualElement CreateSummaryCard(string labelText, string valueText, out Label valueLabel)
        {
            var card = new VisualElement
            {
                style =
                {
                    flexGrow = 1f,
                    flexBasis = 220f,
                    minWidth = 0f,
                    marginRight = 8f,
                    marginBottom = 8f,
                    paddingLeft = 12f,
                    paddingRight = 12f,
                    paddingTop = 10f,
                    paddingBottom = 10f,
                    borderLeftWidth = 1f,
                    borderRightWidth = 1f,
                    borderTopWidth = 1f,
                    borderBottomWidth = 1f,
                    borderLeftColor = PanelBorder,
                    borderRightColor = PanelBorder,
                    borderTopColor = PanelBorder,
                    borderBottomColor = PanelBorder,
                    backgroundColor = PanelBackgroundMuted,
                    borderTopLeftRadius = 6f,
                    borderTopRightRadius = 6f,
                    borderBottomLeftRadius = 6f,
                    borderBottomRightRadius = 6f,
                },
            };

            var label = new Label(labelText)
            {
                style =
                {
                    color = TextSecondary,
                    fontSize = 11f,
                    marginBottom = 3f,
                },
            };
            valueLabel = new Label(valueText)
            {
                style =
                {
                    color = TextPrimary,
                    unityFontStyleAndWeight = FontStyle.Bold,
                    fontSize = 14f,
                    whiteSpace = WhiteSpace.Normal,
                },
            };

            card.Add(label);
            card.Add(valueLabel);
            return card;
        }

        internal static VisualElement CreateKeyValueRow(string labelText, string valueText, out Label valueLabel)
        {
            var row = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Row,
                    flexWrap = Wrap.Wrap,
                    alignItems = Align.FlexStart,
                    marginBottom = 6f,
                },
            };
            var label = new Label(labelText)
            {
                style =
                {
                    color = TextSecondary,
                    unityTextAlign = TextAnchor.UpperLeft,
                    marginRight = 12f,
                    marginBottom = 2f,
                    maxWidth = 240f,
                    whiteSpace = WhiteSpace.Normal,
                },
            };
            valueLabel = new Label(valueText)
            {
                style =
                {
                    flexGrow = 1f,
                    flexBasis = 260f,
                    minWidth = 0f,
                    color = TextPrimary,
                    whiteSpace = WhiteSpace.Normal,
                    unityTextAlign = TextAnchor.UpperLeft,
                },
            };
            row.Add(label);
            row.Add(valueLabel);
            return row;
        }

        internal static Label CreateStatusBadge(string text, RemoteControlWindow.UiStatusTone tone)
        {
            var badge = new Label(text)
            {
                style =
                {
                    marginRight = 6f,
                    marginBottom = 4f,
                    paddingLeft = 8f,
                    paddingRight = 8f,
                    paddingTop = 4f,
                    paddingBottom = 4f,
                    borderLeftWidth = 1f,
                    borderRightWidth = 1f,
                    borderTopWidth = 1f,
                    borderBottomWidth = 1f,
                    borderLeftColor = ResolveToneBorderColor(tone),
                    borderRightColor = ResolveToneBorderColor(tone),
                    borderTopColor = ResolveToneBorderColor(tone),
                    borderBottomColor = ResolveToneBorderColor(tone),
                    borderTopLeftRadius = 4f,
                    borderTopRightRadius = 4f,
                    borderBottomLeftRadius = 4f,
                    borderBottomRightRadius = 4f,
                    backgroundColor = PanelBackgroundMuted,
                    color = ResolveToneTextColor(tone),
                    unityFontStyleAndWeight = FontStyle.Bold,
                },
            };
            return badge;
        }

        internal static Button CreateActionButton(
            string text,
            RemoteControlWindow.UiStatusTone tone,
            System.Action onClick,
            bool primary = false)
        {
            var button = new Button(onClick) { text = text };
            button.style.marginRight = 8f;
            button.style.marginBottom = 8f;
            button.style.minWidth = primary ? 148f : 112f;
            button.style.minHeight = primary ? 34f : 28f;
            button.style.paddingLeft = 10f;
            button.style.paddingRight = 10f;
            button.style.paddingTop = primary ? 6f : 4f;
            button.style.paddingBottom = primary ? 6f : 4f;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.style.borderLeftWidth = 1f;
            button.style.borderRightWidth = 1f;
            button.style.borderTopWidth = 1f;
            button.style.borderBottomWidth = 1f;
            button.style.borderTopLeftRadius = 4f;
            button.style.borderTopRightRadius = 4f;
            button.style.borderBottomLeftRadius = 4f;
            button.style.borderBottomRightRadius = 4f;
            AttachInteractiveChrome(
                button,
                InteractiveButtonKind.Action,
                tone,
                primary,
                selected: false);
            return button;
        }

        internal static Button CreateTabButton(string text, System.Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.style.marginRight = 8f;
            button.style.marginBottom = 6f;
            button.style.minHeight = 28f;
            button.style.minWidth = 96f;
            button.style.paddingLeft = 10f;
            button.style.paddingRight = 10f;
            button.style.paddingTop = 4f;
            button.style.paddingBottom = 4f;
            button.style.unityTextAlign = TextAnchor.MiddleCenter;
            button.style.borderLeftWidth = 1f;
            button.style.borderRightWidth = 1f;
            button.style.borderTopWidth = 1f;
            button.style.borderBottomWidth = 1f;
            button.style.borderTopLeftRadius = 4f;
            button.style.borderTopRightRadius = 4f;
            button.style.borderBottomLeftRadius = 4f;
            button.style.borderBottomRightRadius = 4f;
            AttachInteractiveChrome(
                button,
                InteractiveButtonKind.Tab,
                RemoteControlWindow.UiStatusTone.Neutral,
                primary: false,
                selected: false);
            return button;
        }

        internal static void UpdateActionButtonTone(Button button, RemoteControlWindow.UiStatusTone tone)
        {
            if (button?.userData is not InteractiveButtonChromeState state ||
                state.Kind != InteractiveButtonKind.Action)
            {
                return;
            }

            state.Tone = tone;
            ApplyInteractiveChrome(button, state);
        }

        internal static void SetTabButtonSelected(Button button, bool selected)
        {
            if (button?.userData is not InteractiveButtonChromeState state ||
                state.Kind != InteractiveButtonKind.Tab)
            {
                return;
            }

            state.Selected = selected;
            ApplyInteractiveChrome(button, state);
        }

        internal static void RefreshInteractiveButton(Button button)
        {
            if (button?.userData is not InteractiveButtonChromeState state)
            {
                return;
            }

            ApplyInteractiveChrome(button, state);
        }

        internal static HelpBox CreateHelpBox(string text, HelpBoxMessageType messageType)
        {
            var help = new HelpBox(text, messageType)
            {
                style =
                {
                    marginTop = 2f,
                    marginBottom = 8f,
                },
            };
            return help;
        }

        private static void AttachInteractiveChrome(
            Button button,
            InteractiveButtonKind kind,
            RemoteControlWindow.UiStatusTone tone,
            bool primary,
            bool selected)
        {
            var state = button.userData as InteractiveButtonChromeState;
            if (state == null)
            {
                state = new InteractiveButtonChromeState();
                button.userData = state;

                button.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    if (!button.enabledSelf)
                    {
                        return;
                    }

                    state.State = InteractiveButtonState.Hovered;
                    ApplyInteractiveChrome(button, state);
                });
                button.RegisterCallback<PointerLeaveEvent>(_ =>
                {
                    state.State = InteractiveButtonState.Normal;
                    ApplyInteractiveChrome(button, state);
                });
                button.RegisterCallback<PointerDownEvent>(_ =>
                {
                    if (!button.enabledSelf)
                    {
                        return;
                    }

                    state.State = InteractiveButtonState.Pressed;
                    ApplyInteractiveChrome(button, state);
                });
                button.RegisterCallback<PointerUpEvent>(_ =>
                {
                    state.State = button.enabledSelf
                        ? InteractiveButtonState.Hovered
                        : InteractiveButtonState.Normal;
                    ApplyInteractiveChrome(button, state);
                });
                button.RegisterCallback<PointerCaptureOutEvent>(_ =>
                {
                    state.State = button.enabledSelf
                        ? InteractiveButtonState.Hovered
                        : InteractiveButtonState.Normal;
                    ApplyInteractiveChrome(button, state);
                });
            }

            state.Kind = kind;
            state.Tone = tone;
            state.Primary = primary;
            state.Selected = selected;
            ApplyInteractiveChrome(button, state);
        }

        private static void ApplyInteractiveChrome(Button button, InteractiveButtonChromeState state)
        {
            var enabled = button.enabledSelf;
            var background = state.Kind == InteractiveButtonKind.Tab
                ? ResolveTabButtonBackground(state.Selected, state.State, enabled)
                : ResolveActionButtonBackground(state.Primary, state.State, enabled);
            var border = state.Kind == InteractiveButtonKind.Tab
                ? ResolveTabButtonBorder(state.Selected, state.State, enabled)
                : ResolveActionButtonBorder(state.Tone, state.State, enabled);
            var text = state.Kind == InteractiveButtonKind.Tab
                ? ResolveTabButtonText(state.Selected, state.State, enabled)
                : ResolveActionButtonText(state.Tone, state.State, enabled);

            button.style.backgroundColor = background;
            button.style.color = text;
            button.style.borderLeftColor = border;
            button.style.borderRightColor = border;
            button.style.borderTopColor = border;
            button.style.borderBottomColor = border;
            button.style.opacity = enabled ? 1f : 0.62f;
            button.style.unityFontStyleAndWeight = state.Kind == InteractiveButtonKind.Tab || state.Primary
                ? FontStyle.Bold
                : FontStyle.Normal;
        }

        private static Color ResolveActionButtonBackground(
            bool primary,
            InteractiveButtonState state,
            bool enabled)
        {
            var baseColor = primary ? PanelBackground : PanelBackgroundMuted;
            if (!enabled)
            {
                return BlendColor(baseColor, WindowBackground, 0.34f);
            }

            return state switch
            {
                InteractiveButtonState.Hovered => BlendColor(baseColor, Color.white, primary ? 0.10f : 0.12f),
                InteractiveButtonState.Pressed => BlendColor(baseColor, WindowBackground, primary ? 0.22f : 0.18f),
                _ => baseColor,
            };
        }

        private static Color ResolveActionButtonBorder(
            RemoteControlWindow.UiStatusTone tone,
            InteractiveButtonState state,
            bool enabled)
        {
            var baseColor = enabled ? ResolveToneBorderColor(tone) : PanelBorder;
            if (!enabled)
            {
                return baseColor;
            }

            return state switch
            {
                InteractiveButtonState.Hovered => BlendColor(baseColor, Color.white, 0.12f),
                InteractiveButtonState.Pressed => BlendColor(baseColor, WindowBackground, 0.10f),
                _ => baseColor,
            };
        }

        private static Color ResolveActionButtonText(
            RemoteControlWindow.UiStatusTone tone,
            InteractiveButtonState state,
            bool enabled)
        {
            if (!enabled)
            {
                return new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.78f);
            }

            var baseColor = ResolveToneTextColor(tone);
            return state == InteractiveButtonState.Hovered
                ? BlendColor(baseColor, Color.white, 0.08f)
                : baseColor;
        }

        private static Color ResolveTabButtonBackground(
            bool selected,
            InteractiveButtonState state,
            bool enabled)
        {
            var baseColor = selected ? PanelBackground : PanelBackgroundMuted;
            if (!enabled)
            {
                return BlendColor(baseColor, WindowBackground, 0.28f);
            }

            return state switch
            {
                InteractiveButtonState.Hovered => BlendColor(baseColor, Color.white, selected ? 0.07f : 0.10f),
                InteractiveButtonState.Pressed => BlendColor(baseColor, WindowBackground, selected ? 0.20f : 0.16f),
                _ => baseColor,
            };
        }

        private static Color ResolveTabButtonBorder(
            bool selected,
            InteractiveButtonState state,
            bool enabled)
        {
            var baseColor = !enabled
                ? PanelBorder
                : (selected ? Accent : PanelBorder);
            if (!enabled)
            {
                return baseColor;
            }

            return state switch
            {
                InteractiveButtonState.Hovered => BlendColor(baseColor, Color.white, selected ? 0.08f : 0.14f),
                InteractiveButtonState.Pressed => BlendColor(baseColor, WindowBackground, 0.08f),
                _ => baseColor,
            };
        }

        private static Color ResolveTabButtonText(
            bool selected,
            InteractiveButtonState state,
            bool enabled)
        {
            if (!enabled)
            {
                return new Color(TextSecondary.r, TextSecondary.g, TextSecondary.b, 0.78f);
            }

            if (selected || state != InteractiveButtonState.Normal)
            {
                return TextPrimary;
            }

            return TextSecondary;
        }

        private static Color BlendColor(Color from, Color to, float amount)
        {
            return Color.Lerp(from, to, Mathf.Clamp01(amount));
        }
    }
}
