using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

STS2_MCP.McpMod.TestCardGridSelection();

namespace STS2_MCP
{
    public static partial class McpMod
    {
        public static void TestCardGridSelection()
        {
            var cards = Enumerable.Range(0, 32).Select(i => new CardModel($"Card {i}")).ToList();
            var grid = new NCardGrid(cards);
            var screen = new NDeckEnchantSelectScreen(grid);
            NOverlayStack.Instance.Current = screen;
            var mainConfirm = new NConfirmButton();
            var close = new NBackButton();
            screen.Nodes["Confirm"] = mainConfirm;
            screen.Nodes["%Close"] = close;

            Check(CardGridCandidates(screen, out var observedGrid) == cards && observedGrid == grid,
                "Read every candidate in grid order");
            Check(CardGridConfirmButton(screen, null) == null, "Empty enchant cannot be confirmed");
            Check(CardGridCancelButton(screen, null) == close, "An optional empty enchant can be closed");
            Check(ExecuteSelectGridCard(screen, 32)["status"] is "error", "Out-of-range index is rejected");
            Check(ExecuteSelectGridCard(screen, 31)["status"] is "ok" &&
                screen.Selected.SetEquals(new[] { cards[31] }), "Off-screen index selects the original card");
            Check(ExecuteSelectGridCard(screen, 31)["status"] is "ok" && screen.Selected.Count == 0,
                "The same card can be deselected");
            Check(ExecuteSelectGridCard(screen, 30)["status"] is "ok" &&
                CardGridConfirmButton(screen, null) == mainConfirm, "A valid pick can open the preview");

            foreach (var path in new[] { "%EnchantSinglePreviewContainer", "%EnchantMultiPreviewContainer" })
            {
                var preview = new Control();
                var confirm = new NConfirmButton();
                var cancel = new NBackButton();
                preview.Nodes["Confirm"] = confirm;
                preview.Nodes["Cancel"] = cancel;
                screen.Nodes[path] = preview;

                Check(VisibleCardGridPreview(screen) == preview, "Recognize the visible enchant preview");
                Check(CardGridConfirmButton(screen, preview) == confirm, "Confirm uses the preview button");
                Check(CardGridCancelButton(screen, preview) == cancel, "Cancel uses the preview button");
                confirm.IsEnabled = false;
                Check(CardGridConfirmButton(screen, preview) == null, "Never press main confirm over a preview");
                Check(ExecuteSelectGridCard(screen, 29)["status"] is "error" &&
                    screen.Selected.SetEquals(new[] { cards[30] }), "A preview blocks toggles");
                preview.Visible = false;
                Check(VisibleCardGridPreview(screen) == null, "Ignore hidden previews");
            }

            grid.Visible = false;
            Check(ExecuteSelectGridCard(screen, 29)["status"] is "error", "Reject selection while peeking");
            Console.WriteLine("Card grid selection checks passed.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }

        private static bool IsLiveNode(Control? node) => node != null;
        private static bool IsNodeVisible(Control? node) => node is { Visible: true };
        private static HashSet<CardModel>? SelectedCardModels(NCardGridSelectionScreen screen)
            => (screen as NDeckEnchantSelectScreen)?.Selected;
        private static string? SafeGetText(Func<string> text) => text();
        private static Dictionary<string, object?> Error(string message)
            => new() { ["status"] = "error", ["message"] = message };
    }
}

namespace Godot
{
    public class Control
    {
        public Dictionary<string, Control> Nodes { get; } = new();
        public bool Visible { get; set; } = true;
        public T? GetNodeOrNull<T>(string path) where T : Control
            => Nodes.TryGetValue(path, out var node) ? node as T : null;
    }
}

namespace MegaCrit.Sts2.Core.Models
{
    public sealed class CardModel(string title)
    {
        public string Title { get; } = title;
    }
}

namespace MegaCrit.Sts2.Core.Nodes.Cards
{
    public class NCardGrid(List<CardModel> cards) : Control
    {
        protected readonly List<CardModel> _cards = cards;
    }
}

namespace MegaCrit.Sts2.Core.Nodes.GodotExtensions
{
    public class NClickableControl : Control
    {
        public bool IsEnabled { get; set; } = true;
    }
}

namespace MegaCrit.Sts2.Core.Nodes.CommonUi
{
    public class NConfirmButton : GodotExtensions.NClickableControl;
    public class NBackButton : GodotExtensions.NClickableControl;
}

namespace MegaCrit.Sts2.Core.Nodes.Screens.CardSelection
{
    public abstract class NCardGridSelectionScreen(NCardGrid grid) : Control
    {
        protected readonly NCardGrid _grid = grid;
        protected abstract void OnCardClicked(CardModel card);
    }

    public sealed class NDeckEnchantSelectScreen(NCardGrid grid) : NCardGridSelectionScreen(grid)
    {
        public HashSet<CardModel> Selected { get; } = new();

        protected override void OnCardClicked(CardModel card)
        {
            if (!Selected.Add(card))
                Selected.Remove(card);
        }
    }
}

namespace MegaCrit.Sts2.Core.Nodes.Screens.Overlays
{
    public sealed class NOverlayStack
    {
        public static NOverlayStack Instance { get; } = new();
        public NCardGridSelectionScreen? Current { get; set; }
        public NCardGridSelectionScreen? Peek() => Current;
    }
}
