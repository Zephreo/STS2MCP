using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace STS2_MCP;

public static partial class McpMod
{
    private const BindingFlags CardGridMembers = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    private static readonly FieldInfo? CardSelectionGridField = typeof(NCardGridSelectionScreen).GetField("_grid", CardGridMembers);
    private static readonly FieldInfo? CardGridCardsField = typeof(NCardGrid).GetField("_cards", CardGridMembers);
    private static readonly MethodInfo? CardSelectionClick = typeof(NCardGridSelectionScreen).GetMethod(
        "OnCardClicked", CardGridMembers, binder: null, types: new[] { typeof(CardModel) }, modifiers: null);

    private static readonly string[] CardGridPreviewContainers =
    {
        "%UpgradeSinglePreviewContainer", "%UpgradeMultiPreviewContainer",
        "%EnchantSinglePreviewContainer", "%EnchantMultiPreviewContainer", "%PreviewContainer"
    };

    private static Control? VisibleCardGridPreview(NCardGridSelectionScreen screen)
    {
        foreach (var path in CardGridPreviewContainers)
        {
            var preview = screen.GetNodeOrNull<Control>(path);
            if (IsNodeVisible(preview))
                return preview;
        }
        return null;
    }

    private static T? EnabledCardGridButton<T>(Control container, string path, string? alternative = null)
        where T : NClickableControl
    {
        var button = container.GetNodeOrNull<T>(path);
        if (button == null && alternative != null)
            button = container.GetNodeOrNull<T>(alternative);
        return button is { IsEnabled: true } && IsNodeVisible(button) ? button : null;
    }

    private static NConfirmButton? CardGridConfirmButton(NCardGridSelectionScreen screen, Control? preview)
    {
        // Enchant's preview confirm does nothing for an empty selection, even
        // if the game enables its main Confirm at MinSelect == 0.
        if (screen is NDeckEnchantSelectScreen && SelectedCardModels(screen) is { Count: 0 })
            return null;

        return preview != null
            ? EnabledCardGridButton<NConfirmButton>(preview, "Confirm", "%PreviewConfirm")
            : EnabledCardGridButton<NConfirmButton>(screen, "Confirm", "%Confirm");
    }

    private static NBackButton? CardGridCancelButton(NCardGridSelectionScreen screen, Control? preview)
        => preview != null
            ? EnabledCardGridButton<NBackButton>(preview, "Cancel", "%PreviewCancel")
            : EnabledCardGridButton<NBackButton>(screen, "%Close");

    // The grid keeps its display order here. Its small pool of holders gets
    // reassigned on scroll, so holder indices cannot address all candidates.
    private static IReadOnlyList<CardModel>? CardGridCandidates(NCardGridSelectionScreen screen, out NCardGrid? grid)
    {
        grid = CardSelectionGridField?.GetValue(screen) as NCardGrid;
        return IsLiveNode(grid) ? CardGridCardsField?.GetValue(grid) as IReadOnlyList<CardModel> : null;
    }

    private static Dictionary<string, object?> ExecuteSelectGridCard(NCardGridSelectionScreen screen, int index)
    {
        if (VisibleCardGridPreview(screen) != null)
            return Error("A selection preview is open - use confirm_selection or cancel_selection");

        var cards = CardGridCandidates(screen, out var grid);
        if (cards == null)
            return Error("Card selection grid candidates are unavailable");
        if (!IsNodeVisible(grid))
            return Error("Card selection grid is not visible");
        if (index < 0 || index >= cards.Count)
            return Error($"Card index {index} out of range ({cards.Count} cards available)");
        if (CardSelectionClick == null)
            return Error("Card selection handler is unavailable");

        var card = cards[index];
        string cardName = SafeGetText(() => card.Title) ?? "unknown";
        bool? wasSelected = SelectedCardModels(screen)?.Contains(card);
        try
        {
            // The game's HolderPressed receiver calls this virtual method with
            // the original card model. The screen owns the toggle and preview.
            CardSelectionClick.Invoke(screen, new object[] { card });
        }
        catch (TargetInvocationException ex)
        {
            return Error($"Card selection failed: {ex.InnerException?.Message ?? ex.Message}. Re-read state before retrying.");
        }

        if (IsLiveNode(screen) && ReferenceEquals(NOverlayStack.Instance?.Peek(), screen))
        {
            bool? isSelected = SelectedCardModels(screen)?.Contains(card);
            if (wasSelected.HasValue && isSelected == wasSelected)
                return Error($"The screen did not toggle {cardName}");
        }

        return new Dictionary<string, object?>
        {
            ["status"] = "ok",
            ["message"] = $"Toggling card selection: {cardName}"
        };
    }
}
