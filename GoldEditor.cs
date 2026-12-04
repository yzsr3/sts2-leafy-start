using System.Globalization;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.sts2.Core.Nodes.TopBar;

namespace LeafyStart;

[HarmonyPatch(typeof(NTopBarGold))]
internal static class GoldEditorPatch
{
    private static Player? _updatingHud;

    internal static bool CanEdit(Player? player) => NeowPatch.IsEnabled(player) &&
        RunManager.Instance is { IsInProgress: true, IsCleaningUp: false, IsChangingRooms: false, IsGameOver: false };

    [HarmonyPostfix, HarmonyPatch(nameof(NTopBarGold.Initialize))]
    private static void BindGoldButton(NTopBarGold __instance, Player player)
    {
        if (!NeowPatch.IsEnabled(player))
            return;

        __instance.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        __instance.Released += _ => GoldEditor.Open(__instance, player);
    }

    [HarmonyPrefix, HarmonyPatch("OnFocus")]
    private static bool ShowEditHint(NTopBarGold __instance, Player? ____player)
    {
        if (!CanEdit(____player))
            return true;

        var title = new LocString("static_hover_tips", "MONEY_POUCH.title");
        var description = new LocString("static_hover_tips", "MONEY_POUCH.description").GetFormattedText();
        var tip = new HoverTip(title, description + "\n点击修改金币余额。");
        NHoverTipSet.CreateAndShow(__instance, tip)?.SetGlobalPosition(__instance.GlobalPosition + new Vector2(0, __instance.Size.Y + 20));
        return false;
    }

    internal static void SetAmount(Player player, int amount)
    {
        // The balance setter raises GoldChanged, including shop affordability listeners.
        _updatingHud = player;
        try
        {
            player.Gold = amount;
        }
        finally
        {
            _updatingHud = null;
        }
    }

    [HarmonyPrefix, HarmonyPatch("UpdateGold")]
    private static bool RefreshEditedBalance(Player? ____player, ref int ____currentGold, ref int ____additionalGold,
        MegaLabel ____goldLabel, MegaLabel ____goldPopupLabel)
    {
        if (____player is null || !ReferenceEquals(____player, _updatingHud))
            return true;

        // The base animation counts a change down in steps of at most 75. An arbitrary edit
        // should show the new number immediately, even if a normal gold animation is in flight.
        ____additionalGold = 0;
        ____currentGold = ____player.Gold;
        ____goldLabel.SetTextAutoSize(____currentGold.ToString(CultureInfo.InvariantCulture));
        ____goldPopupLabel.SetTextAutoSize("");
        return false;
    }
}

internal sealed partial class GoldEditor : CenterContainer, IScreenContext
{
    // Native gold gains add to a signed Int32 balance after the editor closes.
    private const int MaxEditableGold = 999_999;
    private readonly NMegaLineEdit _input = new() { Name = "GoldAmount", Alignment = HorizontalAlignment.Center };
    private readonly Label _error = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button _confirm = new() { Name = "GoldConfirm", Text = "确认" };
    private readonly Button _cancel = new() { Name = "GoldCancel", Text = "取消" };
    private Player _player = null!;
    private bool _closed;

    public Control DefaultFocusedControl => _input;

    internal static void Open(NTopBarGold source, Player player)
    {
        if (!GoldEditorPatch.CanEdit(player) || NModalContainer.Instance is not { OpenModal: null } container)
            return;

        var editor = new GoldEditor { Name = "GoldEditor", _player = player, MouseFilter = MouseFilterEnum.Stop };
        editor.Build();
        source.TreeExiting += editor.Close;
        editor.TreeExiting += () =>
        {
            if (GodotObject.IsInstanceValid(source))
                source.TreeExiting -= editor.Close;
        };
        NHoverTipSet.Remove(source);
        container.Add(editor);
        editor.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        editor._input.GrabFocus();
        editor._input.SelectAll();
    }

    private void Build()
    {
        Theme = new Theme
        {
            DefaultFont = new SystemFont { FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC"] },
            DefaultFontSize = 24
        };
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(480, 0) };
        var background = new StyleBoxFlat
        {
            BgColor = new Color("252923"), BorderColor = new Color("bfa56e"),
            ContentMarginLeft = 32, ContentMarginRight = 32, ContentMarginTop = 24, ContentMarginBottom = 24
        };
        background.SetBorderWidthAll(2);
        background.SetCornerRadiusAll(10);
        panel.AddThemeStyleboxOverride("panel", background);
        AddChild(panel);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 12);
        panel.AddChild(content);
        var title = new Label { Text = "修改金币余额", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", new Color("ffe1a0"));
        content.AddChild(title);
        content.AddChild(new Label { Text = $"当前余额  {_player.Gold}", HorizontalAlignment = HorizontalAlignment.Center });
        _input.Text = _player.Gold.ToString(CultureInfo.InvariantCulture);
        _input.VirtualKeyboardType = LineEdit.VirtualKeyboardTypeEnum.Number;
        _input.CustomMinimumSize = new Vector2(0, 48);
        content.AddChild(_input);
        _error.AddThemeFontSizeOverride("font_size", 18);
        content.AddChild(_error);
        var buttons = new HBoxContainer();
        buttons.AddThemeConstantOverride("separation", 16);
        content.AddChild(buttons);
        foreach (var button in new[] { _cancel, _confirm })
        {
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            button.CustomMinimumSize = new Vector2(0, 48);
            button.MouseDefaultCursorShape = CursorShape.PointingHand;
            buttons.AddChild(button);
            button.GuiInput += key => HandleKeys(button, key);
        }
        _input.TextChanged += _ => Validate();
        _input.TextSubmitted += _ => Confirm();
        _input.GuiInput += key => HandleKeys(_input, key);
        _confirm.Pressed += Confirm;
        _cancel.Pressed += Close;
        Validate();
    }

    private static bool TryAmount(string text, out int amount) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out amount) && amount is >= 0 and <= MaxEditableGold;

    private void Validate()
    {
        var valid = TryAmount(_input.Text, out _);
        _confirm.Disabled = !valid;
        _error.Text = valid ? $"输入修改后的余额（0–{MaxEditableGold}）" : $"请输入 0 到 {MaxEditableGold} 的整数";
        _error.Modulate = valid ? new Color("d0c5ae") : new Color("ffb5a0");
    }

    private void HandleKeys(Control control, InputEvent input)
    {
        if (input.IsAction(MegaInput.cancel) || input.IsAction(MegaInput.back) || input.IsAction(MegaInput.pauseAndBack))
        {
            control.AcceptEvent();
            if (input.IsReleased())
                Close();
        }
        else if (control is Button && input.IsAction(MegaInput.select) && !input.IsAction("ui_accept"))
        {
            control.AcceptEvent();
            if (input.IsActionReleased(MegaInput.select))
            {
                if (control == _cancel) Close();
                else Confirm();
            }
        }
    }

    private void Confirm()
    {
        if (_closed || !TryAmount(_input.Text, out int amount))
            return;

        if (GoldEditorPatch.CanEdit(_player))
            GoldEditorPatch.SetAmount(_player, amount);
        Close();
    }

    private void Close()
    {
        if (_closed)
            return;
        _closed = true;
        NModalContainer.Instance?.ClearIfOpen(this);
    }
}
