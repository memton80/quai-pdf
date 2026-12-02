using System.Collections.Specialized;
using Microsoft.UI.Xaml.Controls;
using QuaiPdf.Core.ViewModels;
using Windows.Foundation;

namespace QuaiPdf.App.Views;

/// <summary>
/// Pages par rangées de deux, comme un livre ouvert (mode « Deux pages »), virtualisées comme celles de
/// <see cref="StackLayout"/> : seules les pages proches de l'écran ont un élément, les autres sont recyclées. La place
/// de chaque page vient de sa taille affichée (<see cref="PageItemViewModel.DisplayWidth"/>), connue sans créer
/// l'élément ; le calcul lui-même est dans <see cref="PageSpreads"/>.
/// </summary>
public sealed partial class SpreadLayout : VirtualizingLayout
{
    public int Columns { get; set; } = 2;

    public double Spacing { get; set; } = DocumentViewModel.PageSpacing;

    protected override void InitializeForContextCore(VirtualizingLayoutContext context)
    {
        base.InitializeForContextCore(context);
        context.LayoutState ??= new State();
    }

    protected override void UninitializeForContextCore(VirtualizingLayoutContext context)
    {
        context.LayoutState = null;
        base.UninitializeForContextCore(context);
    }

    protected override Size MeasureOverride(VirtualizingLayoutContext context, Size availableSize)
    {
        var state = context.LayoutState as State ?? new State();
        context.LayoutState = state;
        var count = context.ItemCount;
        var sizes = new (double Width, double Height)[count];
        for (var i = 0; i < count; i++)
        {
            sizes[i] = context.GetItemAt(i) is PageItemViewModel page ? (page.DisplayWidth, page.DisplayHeight) : (0, 0);
        }

        var (slots, width, height) = PageSpreads.Arrange(sizes, Columns, Spacing);
        state.Slots = slots;
        state.Width = width;

        // Pages qui touchent la zone à réaliser (l'écran et ses marges de préchargement).
        var window = context.RealizationRect;
        var first = -1;
        var last = -1;
        for (var i = 0; i < count; i++)
        {
            if (slots[i].Bottom >= window.Y && slots[i].Y <= window.Y + window.Height)
            {
                first = first < 0 ? i : first;
                last = i;
            }
        }

        // Les éléments sortis de la zone sont rendus au repeater, qui les réutilise.
        for (var i = state.First; i >= 0 && i <= state.Last && i < count; i++)
        {
            if (i < first || i > last)
            {
                context.RecycleElement(context.GetOrCreateElementAt(i));
            }
        }

        for (var i = first; i >= 0 && i <= last; i++)
        {
            context.GetOrCreateElementAt(i).Measure(new Size(slots[i].Width, slots[i].Height));
        }

        (state.First, state.Last) = (first, last);
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(VirtualizingLayoutContext context, Size finalSize)
    {
        if (context.LayoutState is not State { Slots: { } slots } state)
        {
            return finalSize;
        }

        // La rangée la plus large est centrée dans la place donnée.
        var offset = Math.Max(0, (finalSize.Width - state.Width) / 2);
        for (var i = state.First; i >= 0 && i <= state.Last && i < slots.Count && i < context.ItemCount; i++)
        {
            var slot = slots[i];
            context.GetOrCreateElementAt(i).Arrange(new Rect(slot.X + offset, slot.Y, slot.Width, slot.Height));
        }

        return finalSize;
    }

    protected override void OnItemsChangedCore(VirtualizingLayoutContext context, object source, NotifyCollectionChangedEventArgs args)
    {
        // Pages toutes remplacées : le repeater a libéré tous les éléments, il n'y a plus rien à recycler.
        if (args.Action == NotifyCollectionChangedAction.Reset && context.LayoutState is State state)
        {
            (state.First, state.Last) = (-1, -1);
        }

        base.OnItemsChangedCore(context, source, args);
    }

    private sealed class State
    {
        public IReadOnlyList<PageSlot>? Slots { get; set; }

        public double Width { get; set; }

        public int First { get; set; } = -1;

        public int Last { get; set; } = -1;
    }
}
