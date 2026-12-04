using Godot;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace LeafyStart;

internal static class CardPoolPicker
{
    public static async Task<CardModel?> ChooseAsync(IReadOnlyList<CardModel> cards, string title)
    {
        if (NOverlayStack.Instance is not { } stack)
            return null;

        var prefs = new CardSelectorPrefs(CardSelectorPrefs.TransformSelectionPrompt, 1);
        var screen = NSimpleCardSelectScreen.Create(cards, prefs);
        screen.Name = "LeafCardPool";
        stack.Push(screen);
        try
        {
            AddSearchBar(screen, stack, cards, title);
            var selected = await screen.CardsSelected();
            // The native screen resolves its selection immediately before popping itself.
            await Task.Yield();
            return selected.FirstOrDefault();
        }
        catch (OperationCanceledException)
        {
            // Removing the picker (including run teardown) cancels CardsSelected in _ExitTree.
            return null;
        }
        finally
        {
            if (GodotObject.IsInstanceValid(stack) && GodotObject.IsInstanceValid(screen) && stack.Peek() == screen)
                stack.Remove(screen);
        }
    }

    private static void AddSearchBar(NSimpleCardSelectScreen screen, NOverlayStack stack,
                                     IReadOnlyList<CardModel> cards, string title)
    {
        var grid = screen.GetNode<NCardGrid>("%CardGrid");
        grid.SetAnchorAndOffset(Side.Top, 0, 250);
        screen.GetNode<Control>("%BottomText").Hide();
        screen.GetNode<Control>("%Confirm").Hide();

        var font = new SystemFont { FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "Noto Sans CJK SC"] };
        var toolbar = new PanelContainer { Name = "CardPoolToolbar" };
        toolbar.Theme = new Theme { DefaultFont = font, DefaultFontSize = 25 };
        toolbar.AddThemeStyleboxOverride("panel", Box("282e29", "847e69"));
        screen.AddChild(toolbar);
        toolbar.SetAnchorAndOffset(Side.Left, 0, 56);
        toolbar.SetAnchorAndOffset(Side.Right, 1, -56);
        toolbar.SetAnchorAndOffset(Side.Top, 0, 164);
        toolbar.SetAnchorAndOffset(Side.Bottom, 0, 238);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 18);
        toolbar.AddChild(row);
        var heading = new Label
        {
            Name = "CardPoolTitle", Text = title,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        heading.AddThemeColorOverride("font_color", new Color("ffe2a4"));
        row.AddChild(heading);
        var search = new NMegaLineEdit
        {
            Name = "CardPoolSearch", PlaceholderText = "搜索牌名或效果",
            CustomMinimumSize = new Vector2(260, 44), ClearButtonEnabled = true
        };
        row.AddChild(search);
        var back = new Button
        {
            Name = "CardPoolBack", Text = "返回",
            CustomMinimumSize = new Vector2(108, 44),
            MouseDefaultCursorShape = Control.CursorShape.PointingHand
        };
        back.AddThemeStyleboxOverride("normal", Box("38473b", "a59d82"));
        back.AddThemeStyleboxOverride("hover", Box("48594b", "d5caaa"));
        back.AddThemeStyleboxOverride("pressed", Box("29352c", "b0aa8f"));
        row.AddChild(back);
        void Return()
        {
            if (stack.Peek() == screen)
                stack.Remove(screen);
        }
        back.Pressed += Return;
        search.FocusNeighborRight = search.GetPathTo(back);
        back.FocusNeighborLeft = back.GetPathTo(search);
        back.GuiInput += input =>
        {
            if (input.IsActionReleased(MegaInput.select) && !input.IsAction("ui_accept"))
            {
                back.AcceptEvent();
                Return();
            }
        };

        var empty = new Label
        {
            Name = "CardPoolEmpty", Text = "没有符合条件的卡牌",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Visible = cards.Count == 0
        };
        empty.AddThemeFontOverride("font", font);
        empty.AddThemeFontSizeOverride("font_size", 28);
        screen.AddChild(empty);
        empty.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);

        // Use the same localized, out-of-combat text as the game's card library.
        var catalog = cards.Select(card => (Card: card, Text: string.Join('\n',
            card.Title, card.GetDescriptionForPile(PileType.None).StripBbCode(), card.Id.Entry))).ToArray();
        search.TextChanged += text =>
        {
            string query = text.Trim();
            var matches = query.Length == 0 ? cards : catalog
                .Where(entry => entry.Text.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .Select(entry => entry.Card).ToArray();
            grid.SetCards(matches, PileType.None, [SortingOrders.Ascending]);
            empty.Visible = matches.Count == 0;
        };
        void FocusFirstCard() => grid.GetTopRowOfCardNodes()?.FirstOrDefault()?.GrabFocus();
        search.TextSubmitted += _ => FocusFirstCard();

        // Native grid navigation loops back to the same card at the upper edge.
        // Watch the focused control because scrolling and filtering recycle the holders.
        var viewport = screen.GetViewport();
        Control? focused = null;
        void Navigate(InputEvent input)
        {
            if (focused is null || stack.Peek() != screen)
                return;
            if (focused == search && search.IsEditing())
                return;
            if (input.IsAction(MegaInput.cancel) || input.IsAction(MegaInput.back) || input.IsAction(MegaInput.pauseAndBack))
            {
                focused.AcceptEvent();
                if (input.IsReleased())
                    Return();
            }
            else if (input.IsActionPressed("ui_up") && focused is NGridCardHolder holder &&
                     holder.FocusNeighborTop == holder.GetPath())
            {
                focused.AcceptEvent();
                search.GrabFocus();
            }
            else if (input.IsActionPressed("ui_down") && (focused == back || focused == search))
            {
                focused.AcceptEvent();
                FocusFirstCard();
            }
        }
        void TrackFocus(Control? next)
        {
            if (GodotObject.IsInstanceValid(focused))
                focused!.GuiInput -= Navigate;
            focused = next is not null && screen.IsAncestorOf(next) ? next : null;
            if (focused is not null)
                focused.GuiInput += Navigate;
        }
        viewport.GuiFocusChanged += TrackFocus;
        TrackFocus(viewport.GuiGetFocusOwner());
        screen.TreeExiting += () =>
        {
            viewport.GuiFocusChanged -= TrackFocus;
            TrackFocus(null);
        };
    }

    private static StyleBoxFlat Box(string fill, string border)
    {
        var style = new StyleBoxFlat { BgColor = new Color(fill), BorderColor = new Color(border) };
        style.SetBorderWidthAll(1);
        style.SetCornerRadiusAll(7);
        style.ContentMarginLeft = style.ContentMarginRight = 16;
        style.ContentMarginTop = style.ContentMarginBottom = 6;
        return style;
    }
}
