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

/// <summary>Rail des volets (pages, plan, recherche, propriétés, formulaire) et recherche dans le texte.</summary>
public sealed partial class DocumentView
{
    // ----- Rail et volets -----

    private void OnRailClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not string tag || !Enum.TryParse<SidePanel>(tag, out var panel))
        {
            return;
        }

        // Second clic sur le volet ouvert : il se referme (comme la barre d'activité de Visual Studio Code).
        if (Settings.ShowThumbnails && panel == _panel)
        {
            Settings.ShowThumbnails = false;
            UpdateRail();
            return;
        }

        OpenPanel(panel);
    }

    /// <summary>Affiche le contenu du volet choisi et le remplit (plan, propriétés) si besoin.</summary>
    private void ShowPanel(SidePanel panel)
    {
        _panel = Enum.IsDefined(panel) ? panel : SidePanel.Pages;
        Thumbnails.Visibility = UiHelpers.VisibleIf(_panel == SidePanel.Pages);
        OutlinePanel.Visibility = UiHelpers.VisibleIf(_panel == SidePanel.Outline);
        SearchPanel.Visibility = UiHelpers.VisibleIf(_panel == SidePanel.Search);
        PropertiesPanel.Visibility = UiHelpers.VisibleIf(_panel == SidePanel.Properties);
        FormPanel.Visibility = UiHelpers.VisibleIf(_panel == SidePanel.Form);
        PanelTitle.Text = Loc.Get(_panel switch
        {
            SidePanel.Outline => "Panel_Outline",
            SidePanel.Search => "Panel_Search",
            SidePanel.Properties => "Panel_Properties",
            SidePanel.Form => "Panel_Form",
            _ => "Panel_Pages",
        });
        UpdateRail();
        RefreshPanel();

        if (_panel == SidePanel.Pages)
        {
            RenderVisibleThumbnails();
        }
    }

    /// <summary>Bouton du rail allumé : celui du volet ouvert (aucun si le volet est fermé).</summary>
    private void UpdateRail()
    {
        var open = Settings.ShowThumbnails;
        PagesButton.IsChecked = open && _panel == SidePanel.Pages;
        OutlineButton.IsChecked = open && _panel == SidePanel.Outline;
        SearchButton.IsChecked = open && _panel == SidePanel.Search;
        PropertiesButton.IsChecked = open && _panel == SidePanel.Properties;
        FormButton.IsChecked = open && _panel == SidePanel.Form;
    }

    /// <summary>Contenu du volet relu après une ouverture ou une modification (plan, propriétés).</summary>
    private void RefreshPanel()
    {
        try
        {
            switch (_panel)
            {
                case SidePanel.Outline:
                    IReadOnlyList<OutlineItemViewModel> outline = ViewModel.HasDocument ? ViewModel.Outline : [];
                    OutlineTree.ItemsSource = outline;
                    NoOutlineText.Visibility = UiHelpers.VisibleIf(outline.Count == 0);
                    break;
                case SidePanel.Properties:
                    _ = RefreshPropertiesAsync();
                    break;
                case SidePanel.Form:
                    _ = RefreshFormAsync();
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Volet {Panel} non rempli", _panel);
        }
    }

    private async Task RefreshPropertiesAsync()
    {
        try
        {
            await ViewModel.RefreshPropertiesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Propriétés du document non affichées");
        }
    }

    private async Task RefreshFormAsync()
    {
        try
        {
            await ViewModel.RefreshFormAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Formulaire du document non affiché");
        }
    }

    private void OnOutlineItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is OutlineItemViewModel item)
        {
            ViewModel.GoToOutlineItem(item);
        }
    }

    // ----- Recherche -----

    private async void OnSearchQuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        try
        {
            var query = args.QueryText.Trim();
            OpenPanel(SidePanel.Search);
            if (query.Length > 0 && query == _lastSearch && ViewModel.HasSearchResults)
            {
                ViewModel.NextSearchResultCommand.Execute(null);
                return;
            }

            ViewModel.SearchQuery = query;
            _lastSearch = query;
            await ViewModel.SearchCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Recherche interrompue");
        }
    }

    private void OnSearchResultClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is SearchResultViewModel result)
        {
            ViewModel.ShowSearchResult(result);
        }
    }

    /// <summary>L'occurrence montrée est sélectionnée dans la liste des résultats, qui défile jusqu'à elle.</summary>
    private void SyncSearchResult()
    {
        var current = ViewModel.CurrentSearchResult;
        if (!ReferenceEquals(SearchResultsList.SelectedItem, current))
        {
            SearchResultsList.SelectedItem = current;
        }

        if (current is not null)
        {
            SearchResultsList.ScrollIntoView(current);
        }
    }

    /// <summary>
    /// Montre une zone d'une page (occurrence trouvée) au premier tiers de l'écran, horizontalement aussi quand la
    /// page est plus large que la zone de lecture.
    /// </summary>
    private void RevealArea(int index, PdfRect area)
    {
        if (index < 0 || index >= ViewModel.Pages.Count)
        {
            return;
        }

        if (ViewModel.CurrentPageNumber != index + 1)
        {
            ViewModel.CurrentPageNumber = index + 1;
        }

        try
        {
            PagesRepeater.UpdateLayout();
            var element = PagesRepeater.GetOrCreateElement(index);
            element.UpdateLayout();
            var origin = element.TransformToVisual(Scroller).TransformPoint(default);
            var zoom = ViewModel.Zoom;
            var y = Math.Clamp(
                Scroller.VerticalOffset + origin.Y + (area.Y * zoom) - (Scroller.ViewportHeight * RevealRatio),
                0,
                Scroller.ScrollableHeight);
            var x = Math.Clamp(
                Scroller.HorizontalOffset + origin.X + (area.X * zoom) - (Scroller.ViewportWidth * RevealRatio),
                0,
                Scroller.ScrollableWidth);
            _scrollTarget = y;
            Scroller.ChangeView(x, y, null, disableAnimation: true);
        }
        catch (Exception ex)
        {
            _scrollTarget = null;
            _logger.LogWarning(ex, "Occurrence de la page {Page} non montrée", index + 1);
        }
    }
}
