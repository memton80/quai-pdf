using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Rectangle = Microsoft.UI.Xaml.Shapes.Rectangle;
using QuaiPdf.App.Localization;
using QuaiPdf.App.Services;
using QuaiPdf.Core.Models;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.Pdf.Text;
using QuaiPdf.Core.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;
using DispatcherQueuePriority = Microsoft.UI.Dispatching.DispatcherQueuePriority;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace QuaiPdf.App.Views;

/// <summary>Vignettes : sélection, glisser-déposer pour réordonner, images.</summary>
public sealed partial class DocumentView
{
    // ----- Vignettes -----

    /// <summary>Sélection des vignettes posée par le code (elle n'est pas renvoyée au view-model).</summary>
    private void SelectThumbnails(IReadOnlyList<int> selection)
    {
        _syncingSelection = true;
        try
        {
            Thumbnails.SelectedItems.Clear();
            foreach (var index in selection)
            {
                if (index >= 0 && index < ViewModel.Pages.Count)
                {
                    Thumbnails.SelectRange(new ItemIndexRange(index, 1));
                }
            }
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    /// <summary>
    /// La page visible a changé et la sélection d'une page l'a suivie : la barre de sélection passe sur sa vignette,
    /// qui défile à l'écran si besoin.
    /// </summary>
    private void OnSelectionFollowedPage()
    {
        try
        {
            SelectThumbnails(ViewModel.SelectedIndices);
            if (ViewModel.SelectedIndices is [var index] && index < ViewModel.Pages.Count)
            {
                Thumbnails.ScrollIntoView(ViewModel.Pages[index]);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Vignette de la page visible non sélectionnée");
        }
    }

    private void OnThumbnailContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue)
        {
            CancelRender(args.ItemContainer);
            if (ThumbnailImage(args.ItemContainer) is { } image)
            {
                image.Source = null;
            }

            return;
        }

        AutomationProperties.SetName(args.ItemContainer, UiHelpers.PageName(args.ItemIndex + 1));
        _ = RenderThumbnailAsync(args.ItemContainer, args.ItemIndex);
    }

    private void RenderVisibleThumbnails()
    {
        for (var i = 0; i < ViewModel.Pages.Count; i++)
        {
            if (Thumbnails.ContainerFromIndex(i) is SelectorItem container)
            {
                AutomationProperties.SetName(container, UiHelpers.PageName(i + 1));
                _ = RenderThumbnailAsync(container, i);
            }
        }
    }

    private async Task RenderThumbnailAsync(SelectorItem container, int index)
    {
        if (ThumbnailImage(container) is not { } image || ViewModel.Rendered is not { } rendered)
        {
            return;
        }

        var request = StartRender(container);
        var scale = XamlRoot?.RasterizationScale ?? 1;
        try
        {
            var page = await rendered.RenderAsync(index, PageItemViewModel.ThumbnailWidth * scale, request.Token);
            if (page is not null && ReferenceEquals(container.Tag, request))
            {
                image.Source = PageImages.ToBitmap(page);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Vignette {Page} non dessinée", index + 1);
        }
        finally
        {
            EndRender(container, request);
        }
    }

    private static Image? ThumbnailImage(SelectorItem container) =>
        container.ContentTemplateRoot is StackPanel panel && panel.Children.Count > 0 && panel.Children[0] is Border { Child: Image image }
            ? image
            : null;

    private void OnThumbnailsSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection)
        {
            return;
        }

        var indices = Thumbnails.SelectedRanges
            .SelectMany(range => Enumerable.Range(range.FirstIndex, (int)range.Length))
            .ToList();
        ViewModel.SetSelection(indices);

        // Un clic sur une vignette montre la page.
        if (e.AddedItems is [PageItemViewModel page])
        {
            ViewModel.GoToPage(page.Number);
        }
    }

    private void OnThumbnailsKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Delete && ViewModel.DeleteCommand.CanExecute(null))
        {
            e.Handled = true;
            ViewModel.DeleteCommand.Execute(null);
        }
        else if (e.Key == VirtualKey.Escape && Thumbnails.SelectedItems.Count > 0)
        {
            e.Handled = true;
            Thumbnails.SelectedItems.Clear();
        }
    }

    private void OnThumbnailsDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        // Les pages glissées deviennent la sélection : elle les suit à leur nouvelle place.
        ViewModel.SetSelection(e.Items.OfType<PageItemViewModel>().Select(p => p.Index));
    }

    private async void OnThumbnailsDragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (args.DropResult != DataPackageOperation.Move)
        {
            return;
        }

        try
        {
            await ViewModel.ReorderAsync(ViewModel.Pages.Select(p => p.Index).ToList());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Réordonnancement des pages interrompu");
        }
    }
}
