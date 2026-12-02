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

/// <summary>Pages de la zone de lecture : images dessinées à la demande, défilement, page visible.</summary>
public sealed partial class DocumentView
{
    // ----- Pages -----

    private void OnPageElementPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            _realized[element] = args.Index;
            _ = RenderPageAsync(element, args.Index);
            DrawSelection(element, args.Index);
            DrawTextBoxes(element, args.Index);
        }
    }

    private void OnPageElementIndexChanged(ItemsRepeater sender, ItemsRepeaterElementIndexChangedEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            _realized[element] = args.NewIndex;
            _ = RenderPageAsync(element, args.NewIndex);
            DrawSelection(element, args.NewIndex);
            DrawTextBoxes(element, args.NewIndex);
        }
    }

    private void OnPageElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (args.Element is FrameworkElement element)
        {
            // Page qui quitte l'écran avec son éditeur ouvert : le texte tapé est gardé.
            if (_editor?.Element == element)
            {
                _ = CloseTextBoxEditorAsync();
            }

            _realized.Remove(element);
            CancelRender(element);
            AnnotationLayer(element)?.Children.Clear();
            if (PageImage(element) is { } image)
            {
                image.Source = null;
            }

            TextLayer(element)?.Children.Clear();
        }
    }

    private void RenderVisiblePages()
    {
        foreach (var (element, index) in _realized.ToList())
        {
            _ = RenderPageAsync(element, index);
        }
    }

    private async Task RenderPageAsync(FrameworkElement element, int index)
    {
        if (PageImage(element) is not { } image
            || ViewModel.Rendered is not { } rendered
            || index >= ViewModel.Pages.Count)
        {
            return;
        }

        var request = StartRender(element);
        var scale = XamlRoot?.RasterizationScale ?? 1;
        try
        {
            var page = await rendered.RenderAsync(index, ViewModel.Pages[index].DisplayWidth * scale, request.Token);
            if (page is not null && ReferenceEquals(element.Tag, request))
            {
                image.Source = PageImages.ToBitmap(page);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Page {Page} non dessinée", index + 1);
        }
        finally
        {
            EndRender(element, request);
        }
    }

    /// <summary>
    /// Nouvelle demande d'image pour une page ou une vignette (gardée dans son <c>Tag</c>) : la précédente est
    /// abandonnée, PDFium passe aux images encore attendues. Seule la dernière demande affiche son image.
    /// </summary>
    private static CancellationTokenSource StartRender(FrameworkElement element)
    {
        CancelRender(element);
        var request = new CancellationTokenSource();
        element.Tag = request;
        return request;
    }

    /// <summary>Abandonne l'image attendue (page ou vignette qui quitte l'écran).</summary>
    private static void CancelRender(FrameworkElement element)
    {
        if (element.Tag is CancellationTokenSource request)
        {
            request.Cancel();
        }

        element.Tag = null;
    }

    private static void EndRender(FrameworkElement element, CancellationTokenSource request)
    {
        if (ReferenceEquals(element.Tag, request))
        {
            element.Tag = null;
        }

        request.Dispose();
    }

    // Une page : Border > TextPageSurface > [Image, Viewbox > Canvas] (voir le modèle dans DocumentView.xaml).
    private static Image? PageImage(FrameworkElement element) =>
        element is Border { Child: TextPageSurface surface } && surface.Children.Count > 0 ? surface.Children[0] as Image : null;

    private static Canvas? TextLayer(FrameworkElement element) =>
        element is Border { Child: TextPageSurface surface } && surface.Children.Count > 1 && surface.Children[1] is Viewbox { Child: Canvas canvas }
            ? canvas
            : null;

    // Une page : Border > TextPageSurface > [Image, Viewbox > Canvas (surlignage), Viewbox > Canvas (zones de texte)].
    private static Canvas? AnnotationLayer(FrameworkElement element) =>
        element is Border { Child: TextPageSurface surface } && surface.Children.Count > 2 && surface.Children[2] is Viewbox { Child: Canvas canvas }
            ? canvas
            : null;

    // ----- Zoom (barre d'état) -----

    private void OnZoomSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        // La valeur suit le zoom (liaison) : seul un geste sur le curseur change le zoom.
        if (ViewModel.HasDocument && Math.Abs((e.NewValue / 100) - ViewModel.Zoom) > 0.005)
        {
            ViewModel.Zoom = e.NewValue / 100;
        }
    }
}
