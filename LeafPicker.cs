using Godot;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace LeafyStart;

internal sealed partial class LeafPicker : Control, IOverlayScreen
{
    private static readonly Vector2 LayoutSize = new(820, 725);
    private readonly TaskCompletionSource<IReadOnlyList<CardModel>?> _result =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<NGridCardHolder> _holders = new();
    private readonly Control _layout = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Font _font = new SystemFont
    {
        FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC"]
    };
    private IReadOnlyList<CardModel> _originals = [];
    private CardModel[] _cards = [];
    private Func<IReadOnlyList<CardModel>> _reroll = null!;
    private Func<int, IReadOnlyList<CardModel>> _choices = null!;
    private NOverlayStack _stack = null!;
    private Button _rollButton = null!;
    private bool _confirmed;
    private bool _choosingCard;

    public static Task<IReadOnlyList<CardModel>?> ChooseAsync(
        IReadOnlyList<CardModel> originals, IReadOnlyList<CardModel> initial,
        Func<IReadOnlyList<CardModel>> reroll, Func<int, IReadOnlyList<CardModel>> choices)
    {
        if (NOverlayStack.Instance is not { } stack)
            return Task.FromResult<IReadOnlyList<CardModel>?>(null);

        var picker = new LeafPicker
        {
            Name = "LeafPicker",
            MouseFilter = MouseFilterEnum.Stop,
            _stack = stack,
            _originals = originals,
            _cards = initial.ToArray(),
            _reroll = reroll,
            _choices = choices
        };
        picker.TreeExiting += () => picker._result.TrySetResult(null);
        stack.Push(picker);
        return picker._result.Task;
    }

    public NetScreenType ScreenType => NetScreenType.CardSelection;
    public bool UseSharedBackstop => true;
    public Control DefaultFocusedControl => _rollButton;

    public void AfterOverlayOpened()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_layout);
        _layout.Size = LayoutSize;
        PlaceLayout();
        Resized += PlaceLayout;

        AddLabel("树叶药膏", 0, 12, LayoutSize.X, 64, 42, new Color("ffe1a0"));
        for (int i = 0; i < _cards.Length; i++)
        {
            float x = LayoutSize.X / 2 + (i - (_cards.Length - 1) / 2f) * 365f;
            AddLabel(_originals[i].Title + "变化为", x - 155, 96, 310, 42, 25, new Color("e8dfcf"));
            AddCard(i, x);
            int slot = i;
            AddButton($"PickCard{i}", "自选这张牌", new Rect2(x - 100, 553, 200, 48),
                () => TaskHelper.RunSafely(PickCard(slot)), primary: false, fontSize: 23);
        }

        _rollButton = AddButton("Reroll", "再摇一次", new Rect2(145, 638, 240, 66), Reroll, primary: false);
        var confirmButton = AddButton("Confirm", "就用这组", new Rect2(435, 638, 240, 66), Confirm, primary: true);
        _rollButton.FocusNeighborRight = _rollButton.GetPathTo(confirmButton);
        confirmButton.FocusNeighborLeft = confirmButton.GetPathTo(_rollButton);
        _rollButton.GrabFocus();
    }

    private void PlaceLayout()
    {
        float scale = Mathf.Clamp(Mathf.Min(Size.X / (LayoutSize.X + 32), Size.Y / (LayoutSize.Y + 32)), 0.01f, 1.2f);
        _layout.Scale = Vector2.One * scale;
        _layout.Position = (Size - LayoutSize * scale) * 0.5f;
    }

    private void AddCard(int index, float centerX)
    {
        var card = NCard.Create(_cards[index])!;
        var holder = NGridCardHolder.Create(card)!;
        _layout.AddChild(holder);
        holder.Position = new Vector2(centerX, 365);
        holder.Pressed += _ => Inspect(index);
        holder.AltPressed += _ => Inspect(index);
        card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
        _holders.Add(holder);
    }

    private void Inspect(int index)
    {
        if (!_result.Task.IsCompleted && IsVisibleInTree())
            NGame.Instance?.GetInspectCardScreen().Open(_cards.ToList(), index);
    }

    private void Reroll()
    {
        if (_result.Task.IsCompleted || _choosingCard || !IsVisibleInTree())
            return;

        var next = _reroll();
        for (int i = 0; i < _holders.Count; i++)
            _holders[i].ReassignToCard(next[i], PileType.None, null, ModelVisibility.Visible);
        _cards = next.ToArray();
    }

    private async Task PickCard(int slot)
    {
        if (_result.Task.IsCompleted || _choosingCard || !IsVisibleInTree() || _stack.Peek() != this)
            return;

        _choosingCard = true;
        try
        {
            var selected = await CardPoolPicker.ChooseAsync(_choices(slot), $"选择「{_originals[slot].Title}」的变化结果");
            if (selected is null || _result.Task.IsCompleted)
                return;

            _holders[slot].ReassignToCard(selected, PileType.None, null, ModelVisibility.Visible);
            _cards[slot] = selected;
        }
        finally
        {
            _choosingCard = false;
        }
    }

    private void Confirm()
    {
        if (_result.Task.IsCompleted || _choosingCard || !IsVisibleInTree())
            return;
        _confirmed = true;
        _stack.Remove(this);
    }

    public void AfterOverlayClosed()
    {
        _result.TrySetResult(_confirmed ? _cards : null);
        QueueFree();
    }

    public void AfterOverlayShown() => Show();
    public void AfterOverlayHidden() => Hide();

    private void AddLabel(string text, float x, float y, float width, float height, int fontSize, Color color)
    {
        var label = new Label
        {
            Text = text,
            Position = new Vector2(x, y),
            Size = new Vector2(width, height),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore
        };
        label.AddThemeFontOverride("font", _font);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        _layout.AddChild(label);
    }

    private Button AddButton(string name, string text, Rect2 bounds, Action pressed, bool primary, int fontSize = 28)
    {
        var button = new Button
        {
            Name = name,
            Text = text,
            Position = bounds.Position,
            Size = bounds.Size,
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        button.AddThemeFontOverride("font", _font);
        button.AddThemeFontSizeOverride("font_size", fontSize);
        button.AddThemeStyleboxOverride("normal", primary
            ? ButtonStyle("d7b677", "f4d599") : ButtonStyle("344038", "a59e81"));
        button.AddThemeStyleboxOverride("hover", primary
            ? ButtonStyle("edcf91", "fff0c5") : ButtonStyle("47564a", "d5caaa"));
        button.AddThemeStyleboxOverride("pressed", primary
            ? ButtonStyle("c3a164", "dfbc79") : ButtonStyle("29332d", "b2ad94"));
        var focus = ButtonStyle("000000", "fff0c5");
        focus.DrawCenter = false;
        focus.SetExpandMarginAll(4);
        button.AddThemeStyleboxOverride("focus", focus);
        var ink = primary ? new Color("241b12") : new Color("fff0ce");
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color",
                                      "font_hover_pressed_color", "font_focus_color" })
            button.AddThemeColorOverride(state, ink);
        button.Pressed += pressed;
        button.GuiInput += input =>
        {
            // Godot handles ui_accept. The game's remappable controller select
            // action has its own name and should activate the same focused button.
            if (!input.IsAction(MegaInput.select) || input.IsAction("ui_accept"))
                return;
            button.AcceptEvent();
            if (input.IsActionReleased(MegaInput.select))
                pressed();
        };
        _layout.AddChild(button);
        return button;
    }

    private static StyleBoxFlat ButtonStyle(string fill, string border)
    {
        var style = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border) };
        style.SetBorderWidthAll(2);
        style.SetCornerRadiusAll(8);
        return style;
    }
}
