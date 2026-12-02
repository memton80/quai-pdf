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

/// <summary>Souris et clavier sur les pages : sélection du texte, liens, notes, annotations de texte.</summary>
public sealed partial class DocumentView
{
    // ----- Texte : sélection à la souris, surlignage -----

    private void OnPagesPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(PagesRepeater);
        if (!point.Properties.IsLeftButtonPressed || !ViewModel.HasDocument)
        {
            // Clic droit : la sélection reste, le menu « Copier » s'ouvre ; sans texte sélectionné, le surlignage sous
            // le pointeur est choisi (« Supprimer le surlignage »).
            if (point.Properties.IsRightButtonPressed && !ViewModel.HasTextSelection && PageUnder(e) is { } target)
            {
                ViewModel.SelectHighlight(ViewModel.HighlightAt(target.Index, target.Point));
                ViewModel.SelectStamp(ViewModel.StampAt(target.Index, target.Point));
            }

            return;
        }

        // Le clavier suit la lecture (Ctrl+C, Ctrl+A, Échap, Suppr), même si un champ avait le focus. Un éditeur de zone
        // de texte ouvert perd le focus : son texte est enregistré.
        Scroller.Focus(FocusState.Pointer);
        if (PageUnder(e) is not { } hit)
        {
            ViewModel.ClearTextSelection();
            return;
        }

        // Outil « Image » : appuyer puis glisser trace le cadre de l'image ; un simple clic la pose à sa taille par défaut.
        if (ViewModel.IsImageToolActive && ViewModel.CanEdit && ElementOf(hit.Index) is { } frameElement
            && PagesRepeater.CapturePointer(e.Pointer))
        {
            ViewModel.ClearTextSelection();
            _imageFrame = new ImageFrame(hit.Index, frameElement, hit.Point);
            e.Handled = true;
            return;
        }

        // Une image posée (signature) : un clic la sélectionne (Suppr la retire).
        if (!ViewModel.IsTextToolActive && !ViewModel.IsNoteToolActive && ViewModel.StampAt(hit.Index, hit.Point) is { } stamp)
        {
            ViewModel.ClearTextSelection();
            ViewModel.SelectStamp(stamp);
            e.Handled = true;
            return;
        }

        ViewModel.SelectStamp(null);

        // Outil « Note » : un clic pose une note ; sans outil, un clic sur une note l'ouvre.
        if (ViewModel.IsNoteToolActive && ViewModel.CanEdit)
        {
            ViewModel.ClearTextSelection();
            _ = AddNoteAsync(hit.Index, hit.Point);
            e.Handled = true;
            return;
        }

        if (!ViewModel.IsTextToolActive && ViewModel.NoteAt(hit.Index, hit.Point) is { } note)
        {
            ViewModel.ClearTextSelection();
            _ = OpenNoteAsync(note);
            e.Handled = true;
            return;
        }

        if (PressTextBox(hit.Index, hit.Point, e))
        {
            e.Handled = true;
            return;
        }

        var extend = (e.KeyModifiers & VirtualKeyModifiers.Shift) != 0;
        _pressedLink = extend || ViewModel.IsTextToolActive || ViewModel.IsHighlightToolActive
            ? null
            : ViewModel.LinkAt(hit.Index, hit.Point);
        if (ViewModel.BeginTextSelection(hit.Index, hit.Point, extend))
        {
            _selectingText = PagesRepeater.CapturePointer(e.Pointer);
            e.Handled = true;
        }
        else
        {
            // Page sans texte (scan) : un clic peut quand même choisir un surlignage posé par un autre logiciel.
            ViewModel.SelectHighlight(ViewModel.HighlightAt(hit.Index, hit.Point));
        }
    }

    private void OnPagesPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_drag is not null)
        {
            DragTextBox(e);
            e.Handled = true;
            return;
        }

        if (_imageFrame is { } frame)
        {
            if (AnnotationLayer(frame.Element) is { } layer && frame.Page < ViewModel.Pages.Count)
            {
                var size = ViewModel.Pages[frame.Page].Size;
                var position = e.GetCurrentPoint(layer).Position;
                frame.End = new PdfPoint(Math.Clamp(position.X, 0, size.Width), Math.Clamp(position.Y, 0, size.Height));
                DrawTextBoxes(frame.Element, frame.Page);
            }

            e.Handled = true;
            return;
        }

        if (!_selectingText)
        {
            HoverTextBox(e);
            return;
        }

        // Glisser au-delà du haut ou du bas de la zone de lecture : les pages défilent.
        var inReader = e.GetCurrentPoint(Scroller).Position.Y;
        if (inReader < 0 || inReader > Scroller.ViewportHeight)
        {
            var step = inReader < 0 ? -DragScrollStep : DragScrollStep;
            Scroller.ChangeView(null, Scroller.VerticalOffset + step, null, disableAnimation: true);
        }

        if (PageUnder(e) is { } hit)
        {
            ViewModel.ExtendTextSelection(hit.Index, hit.Point);
        }

        e.Handled = true;
    }

    private void OnPagesPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_imageFrame is { } placed)
        {
            _imageFrame = null;
            PagesRepeater.ReleasePointerCapture(e.Pointer);
            DrawTextBoxes(placed.Element, placed.Page);
            _ = PlaceImageAsync(placed.Page, placed.Rect);
            return;
        }

        if (_drag is { } drag)
        {
            _drag = null;
            PagesRepeater.ReleasePointerCapture(e.Pointer);
            if (drag.Moved && drag.Target is { } target)
            {
                _ = MoveTextBoxAsync(drag.Box, target);
            }
            else
            {
                DrawVisibleTextBoxes();
            }

            return;
        }

        if (_selectingText)
        {
            _selectingText = false;
            PagesRepeater.ReleasePointerCapture(e.Pointer);
            if (PageUnder(e) is { } hit)
            {
                _ = CompleteTextSelectionAsync(hit.Index, hit.Point);
            }
        }

        // Simple clic sur un lien (pas de texte balayé, relâché sur le même lien) : on le suit, comme dans Edge.
        if (_pressedLink is { } link)
        {
            _pressedLink = null;
            if (!ViewModel.HasTextSelection && PageUnder(e) is { } over
                && ReferenceEquals(ViewModel.LinkAt(over.Index, over.Point), link))
            {
                _ = FollowLinkAsync(link);
            }
        }
    }

    private async Task PlaceImageAsync(int page, PdfRect frame)
    {
        try
        {
            await ViewModel.PlaceImageAsync(page, frame);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Image non posée");
        }
    }

    private async Task AddNoteAsync(int page, PdfPoint point)
    {
        try
        {
            await ViewModel.AddNoteAsync(page, point);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Note non posée");
        }
    }

    private async Task OpenNoteAsync(PdfNote note)
    {
        try
        {
            await ViewModel.OpenNoteAsync(note);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Note non ouverte");
        }
    }

    private async Task FollowLinkAsync(PdfLink link)
    {
        try
        {
            await ViewModel.FollowLinkAsync(link);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lien non suivi");
        }
    }

    /// <summary>Bouton relâché : avec le surligneur, le texte balayé est surligné ; un simple clic choisit un surlignage.</summary>
    private async Task CompleteTextSelectionAsync(int page, PdfPoint point)
    {
        try
        {
            await ViewModel.CompleteTextSelectionAsync(page, point);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Surlignage interrompu");
        }
    }

    private void OnPagesDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (PageUnder(e.GetPosition) is { } hit)
        {
            // Double-clic sur une zone de texte : on la modifie ; ailleurs, on sélectionne un mot.
            if (ViewModel.CanEdit && ViewModel.TextBoxAt(hit.Index, hit.Point) is { CanEditText: true } box)
            {
                OpenTextBoxEditor(box.Page, box, new PdfPoint(box.Area.X, box.Area.Y));
            }
            else
            {
                ViewModel.SelectWordAt(hit.Index, hit.Point);
                if (ViewModel.IsHighlightToolActive)
                {
                    _ = CompleteTextSelectionAsync(hit.Index, hit.Point);
                }
            }

            e.Handled = true;
        }
    }

    private void OnScrollerKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var box = ViewModel.SelectedTextBox;
        var highlight = ViewModel.SelectedHighlight;
        var stamp = ViewModel.SelectedStamp;
        switch (e.Key)
        {
            case VirtualKey.Delete when stamp is { CanDelete: true } && ViewModel.CanEdit:
                _ = ViewModel.DeleteSelectedStampCommand.ExecuteAsync(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape when stamp is not null:
                ViewModel.SelectStamp(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape when ViewModel.IsImageToolActive:
                ViewModel.IsImageToolActive = false;
                e.Handled = true;
                break;
            case VirtualKey.Delete when highlight is { CanEdit: true } && ViewModel.CanEdit:
                _ = ViewModel.DeleteSelectedHighlightCommand.ExecuteAsync(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape when highlight is not null:
                ViewModel.SelectHighlight(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape when ViewModel.IsHighlightToolActive:
                ViewModel.IsHighlightToolActive = false;
                e.Handled = true;
                break;
            case VirtualKey.Delete when box is { CanDelete: true } && ViewModel.CanEdit:
                _ = ViewModel.DeleteSelectedTextBoxCommand.ExecuteAsync(null);
                e.Handled = true;
                break;
            case VirtualKey.Enter or VirtualKey.F2 when box is { CanEditText: true } && ViewModel.CanEdit:
                OpenTextBoxEditor(box.Page, box, new PdfPoint(box.Area.X, box.Area.Y));
                e.Handled = true;
                break;
            case VirtualKey.Escape when box is not null:
                ViewModel.SelectTextBox(null);
                e.Handled = true;
                break;
            case VirtualKey.Escape when ViewModel.IsNoteToolActive:
                ViewModel.IsNoteToolActive = false;
                e.Handled = true;
                break;
            case VirtualKey.Escape when ViewModel.IsTextToolActive:
                ViewModel.IsTextToolActive = false;
                e.Handled = true;
                break;
            case VirtualKey.Escape when ViewModel.HasTextSelection:
                ViewModel.ClearTextSelection();
                e.Handled = true;
                break;
        }
    }

    private (int Index, PdfPoint Point)? PageUnder(PointerRoutedEventArgs e) =>
        PageUnder(element => e.GetCurrentPoint(element).Position);

    /// <summary>
    /// Page sous le pointeur (ou la plus proche, entre deux pages), et le point sur cette page en pixels à 100 %.
    /// </summary>
    private (int Index, PdfPoint Point)? PageUnder(Func<UIElement, Windows.Foundation.Point> position)
    {
        (int Index, FrameworkElement Element, double Distance)? best = null;
        foreach (var (element, index) in _realized)
        {
            var y = position(element).Y;
            var distance = y < 0 ? -y : y > element.ActualHeight ? y - element.ActualHeight : 0;
            if (best is null || distance < best.Value.Distance)
            {
                best = (index, element, distance);
            }
        }

        if (best is not { } page || TextLayer(page.Element) is not { } layer || page.Index >= ViewModel.Pages.Count)
        {
            return null;
        }

        // Repère du surlignage : la page à 100 %, quelle que soit la mise à l'échelle.
        var size = ViewModel.Pages[page.Index].Size;
        var point = position(layer);
        return (page.Index, new PdfPoint(Math.Clamp(point.X, 0, size.Width), Math.Clamp(point.Y, 0, size.Height)));
    }

    private void DrawVisibleSelections()
    {
        foreach (var (element, index) in _realized)
        {
            DrawSelection(element, index);
        }
    }

    private void DrawSelection(FrameworkElement element, int index)
    {
        if (TextLayer(element) is not { } layer)
        {
            return;
        }

        layer.Children.Clear();
        try
        {
            var style = (Style)Application.Current.Resources["TextHighlightStyle"];
            foreach (var rect in ViewModel.TextSelectionRects(index))
            {
                var highlight = new Rectangle { Width = rect.Width, Height = rect.Height, Style = style };
                Canvas.SetLeft(highlight, rect.X);
                Canvas.SetTop(highlight, rect.Y);
                layer.Children.Add(highlight);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Surlignage de la page {Page} impossible", index + 1);
        }
    }
}
