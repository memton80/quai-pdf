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

/// <summary>
/// Un onglet : barre de commandes, rail et volets (vignettes, plan, recherche, propriétés), pages et barre d'état.
/// Les images des pages sont dessinées à la demande, seulement pour les pages à l'écran.
/// </summary>
public sealed partial class DocumentView : UserControl
{
    // Hauteur de l'écran au-dessus d'une occurrence montrée (elle n'arrive pas collée au bord).
    private const double RevealRatio = 0.3;

    // Délai avant de redessiner les pages après un changement de zoom (le zoom au clavier ou à la molette se répète).
    private static readonly TimeSpan ZoomRenderDelay = TimeSpan.FromMilliseconds(150);

    // Espace entre deux pages (PageSpacing dans Styles/Common.xaml).
    private const double PageSpacing = 16;

    // Pages à l'écran (ou juste autour), avec leur indice.
    private readonly Dictionary<FrameworkElement, int> _realized = [];
    private readonly ILogger<DocumentView> _logger;
    private readonly DispatcherQueueTimer _zoomTimer;

    // La sélection des vignettes est modifiée par le code (après une modification) : ne pas la renvoyer au view-model.
    private bool _syncingSelection;

    // Défilement demandé par le code (aller à une page) : position visée. Tant que la lecture y est, la page visible
    // est celle demandée (la dernière page, trop courte pour monter en haut de l'écran, n'atteindrait jamais le
    // repère). Une position et non un drapeau : si la page est déjà là, aucun ViewChanged ne vient l'effacer, et le
    // défilement suivant de l'utilisateur, ailleurs, doit compter.
    private double? _scrollTarget;

    // Écart toléré entre la position visée et la position atteinte (arrondis de mise à l'échelle).
    private const double ScrollTolerance = 1;

    // Bouton de la souris enfoncé sur une page : le glisser étend la sélection de texte.
    private bool _selectingText;

    // Lien sous le pointeur quand le bouton s'est enfoncé : un simple clic (sans glisser) le suit.
    private PdfLink? _pressedLink;

    // Défilement automatique quand le glisser sort de la zone de lecture (pixels par mouvement de souris).
    private const double DragScrollStep = 24;

    // Volet choisi dans le rail (sa visibilité est le réglage commun ShowThumbnails).
    private SidePanel _panel;

    // Dernière recherche lancée : Entrée de nouveau sur le même texte passe au résultat suivant.
    private string? _lastSearch;

    // Zoom avant le passage à deux pages côte à côte, rendu au retour à une page.
    private double? _zoomBeforeTwoPages;

    // Zones de texte : déplacement en cours, zone survolée, éditeur ouvert. Image : cadre en cours de tracé.
    private ImageFrame? _imageFrame;
    private TextBoxDrag? _drag;
    private PdfTextBox? _hover;
    private TextBoxEditor? _editor;

    // Un glisser plus court que ceci est un simple clic (la zone est sélectionnée, pas déplacée).
    private const double DragThreshold = 3;

    /// <summary>Vue de l'onglet affiché (nécessaire au compilateur XAML ; la fenêtre passe toujours le document).</summary>
    public DocumentView()
        : this(App.Current.Services.GetRequiredService<WorkspaceViewModel>().Selected)
    {
    }

    public DocumentView(DocumentViewModel viewModel)
    {
        var services = App.Current.Services;
        ViewModel = viewModel;
        Workspace = services.GetRequiredService<WorkspaceViewModel>();
        Settings = services.GetRequiredService<SettingsViewModel>();
        Dialogs = services.GetRequiredService<DialogService>();
        _logger = services.GetRequiredService<ILogger<DocumentView>>();
        InitializeComponent();

        _zoomTimer = DispatcherQueue.CreateTimer();
        _zoomTimer.Interval = ZoomRenderDelay;
        _zoomTimer.IsRepeating = false;
        _zoomTimer.Tick += (_, _) => RenderVisiblePages();

        ViewModel.ContentChanged += OnContentChanged;
        ViewModel.ScrollRequested += (_, index) => ScrollToPage(index);
        ViewModel.RevealRequested += (_, e) => RevealArea(e.Page, e.Area);
        ViewModel.SelectionFollowedPage += (_, _) => OnSelectionFollowedPage();
        ViewModel.TextSelectionChanged += (_, _) => DrawVisibleSelections();
        ViewModel.TextBoxesChanged += (_, _) => DrawVisibleTextBoxes();
        ViewModel.HighlightsChanged += (_, _) => DrawVisibleTextBoxes();
        ViewModel.StampsChanged += (_, _) => DrawVisibleTextBoxes();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Settings.PropertyChanged += OnSettingsPropertyChanged;

        Scroller.SizeChanged += (_, e) =>
        {
            ViewModel.ViewportHeight = e.NewSize.Height;
            ViewModel.ViewportWidth = e.NewSize.Width;
        };
        Scroller.AddHandler(PointerWheelChangedEvent, new PointerEventHandler(OnScrollerPointerWheelChanged), handledEventsToo: true);
        ShowPanel(Settings.SidePanel);
    }

    public DocumentViewModel ViewModel { get; }

    public WorkspaceViewModel Workspace { get; }

    public SettingsViewModel Settings { get; }

    /// <summary>Volet choisi dans le rail (test de fumée).</summary>
    internal SidePanel ActivePanel => _panel;

    /// <summary>Entrées du plan affichées (test de fumée).</summary>
    internal int OutlineItemCount => (OutlineTree.ItemsSource as IReadOnlyCollection<OutlineItemViewModel>)?.Count ?? 0;

    /// <summary>Vue retirée de la fenêtre (onglet fermé) : elle ne suit plus les réglages communs.</summary>
    public void Detach()
    {
        _ = CloseTextBoxEditorAsync(cancel: true);
        Settings.PropertyChanged -= OnSettingsPropertyChanged;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _zoomTimer.Stop();
    }

    /// <summary>Ctrl+F : le curseur va dans le champ de recherche.</summary>
    public void FocusSearch()
    {
        if (ViewModel.HasDocument)
        {
            SearchBox.Focus(FocusState.Keyboard);
        }
    }

    /// <summary>Ouvre un volet (rail, Ctrl+F, test de fumée).</summary>
    public void OpenPanel(SidePanel panel)
    {
        Settings.SidePanel = panel;
        Settings.ShowThumbnails = true;
        ShowPanel(panel);
    }

    private DialogService Dialogs { get; }

    /// <summary>Numéro affiché dans la barre d'outils (test de fumée).</summary>
    internal int ShownPageNumber => (int)Math.Round(PageBox.Value);

    /// <summary>Bandeau « Lecture seule » visible (test de fumée).</summary>
    internal bool ReadOnlyBannerShown => ReadOnlyBar.IsOpen && ReadOnlyBar.Visibility == Visibility.Visible;

    /// <summary>Nombre de pages dessinées à l'écran (test de fumée).</summary>
    internal int RenderedPageCount => _realized.Keys.Count(e => PageImage(e) is { Source: not null });

    /// <summary>Rectangles de surlignage du texte à l'écran (test de fumée).</summary>
    internal int HighlightCount => _realized.Keys.Sum(e => TextLayer(e)?.Children.Count ?? 0);

    /// <summary>Vignettes sélectionnées, dans l'ordre (test de fumée).</summary>
    internal IReadOnlyList<int> SelectedThumbnails =>
        [.. Thumbnails.SelectedRanges.SelectMany(range => Enumerable.Range(range.FirstIndex, (int)range.Length)).Order()];

    /// <summary>Coin haut gauche d'une page à l'écran, si elle a un élément (test de fumée).</summary>
    internal Windows.Foundation.Point? PagePosition(int index) =>
        _realized.FirstOrDefault(p => p.Value == index).Key is { } element
            ? element.TransformToVisual(Scroller).TransformPoint(default)
            : null;

    /// <summary>Fait défiler la lecture tout en bas, comme l'utilisateur (test de fumée).</summary>
    internal void ScrollReaderToEnd() => Scroller.ChangeView(null, Scroller.ScrollableHeight, null, disableAnimation: true);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DocumentViewModel.Zoom):
                OnZoomChanged();
                break;
            case nameof(DocumentViewModel.CurrentSearchResult):
                SyncSearchResult();
                break;
            case nameof(DocumentViewModel.IsTwoPages):
                ShowTwoPages();
                break;
        }
    }

    /// <summary>
    /// Une page par rangée, ou deux côte à côte : la disposition des pages change, la page en cours reste à l'écran et le
    /// zoom s'ajuste à la nouvelle largeur.
    /// </summary>
    private void ShowTwoPages()
    {
        var anchor = ViewModel.CurrentPageNumber - 1;
        PagesRepeater.Layout = ViewModel.IsTwoPages ? new SpreadLayout { Columns = 2, Spacing = PageSpacing } : SinglePageLayout;
        if (ViewModel.IsTwoPages)
        {
            _zoomBeforeTwoPages = ViewModel.Zoom;
            ViewModel.FitWidthCommand.Execute(null);
        }
        else if (_zoomBeforeTwoPages is { } zoom)
        {
            // Retour à une page : le zoom d'avant.
            ViewModel.Zoom = zoom;
            _zoomBeforeTwoPages = null;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ScrollToPage(anchor));
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.ShowThumbnails))
        {
            UpdateRail();
        }
    }

    /// <summary>Nouveau contenu : pages redessinées, sélection et position rétablies.</summary>
    private void OnContentChanged(object? sender, DocumentChangedEventArgs e)
    {
        // Un souci d'affichage (sélection, défilement) ne doit jamais faire échouer l'ouverture ou la modification.
        try
        {
            ShowChange(e);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Mise à jour de l'affichage incomplète");
        }
    }

    private void ShowChange(DocumentChangedEventArgs e)
    {
        SelectThumbnails(e.Selection);
        RenderVisiblePages();
        DrawVisibleTextBoxes();
        RenderVisibleThumbnails();
        RefreshPanel();

        if (e.ScrollTo is { } page)
        {
            ScrollToPage(page);
            if (page < ViewModel.Pages.Count)
            {
                Thumbnails.ScrollIntoView(ViewModel.Pages[page]);
            }
        }
    }

    private void OnZoomChanged()
    {
        // La page en haut de l'écran le reste après le changement de zoom.
        var anchor = ViewModel.CurrentPageNumber - 1;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => ScrollToPage(anchor));
        _zoomTimer.Stop();
        _zoomTimer.Start();
    }

    private void ScrollToPage(int index)
    {
        if (index < 0 || index >= ViewModel.Pages.Count)
        {
            return;
        }

        // La page demandée est la page visible (après un zoom, la mise en page a pu en annoncer une autre entre-temps).
        if (ViewModel.CurrentPageNumber != index + 1)
        {
            ViewModel.CurrentPageNumber = index + 1;
        }

        try
        {
            PagesRepeater.UpdateLayout();
            var element = PagesRepeater.GetOrCreateElement(index);
            element.UpdateLayout();

            // Haut de la page en haut de l'écran, dans la limite du défilement possible (dernières pages).
            var top = element.TransformToVisual(Scroller).TransformPoint(default).Y;
            _scrollTarget = Math.Clamp(Scroller.VerticalOffset + top, 0, Scroller.ScrollableHeight);
            element.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false, VerticalAlignmentRatio = 0 });
        }
        catch (Exception ex)
        {
            _scrollTarget = null;
            _logger.LogWarning(ex, "Défilement jusqu'à la page {Page} impossible", index + 1);
        }
    }

    private void OnScrollerViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (_scrollTarget is { } target)
        {
            if (Math.Abs(Scroller.VerticalOffset - target) <= ScrollTolerance)
            {
                // Arrivé à la page demandée : elle est déjà la page visible.
                if (!e.IsIntermediate)
                {
                    _scrollTarget = null;
                }

                return;
            }

            // L'utilisateur fait défiler ailleurs (ou la page demandée était déjà à l'écran).
            _scrollTarget = null;
        }

        // Pendant le défilement aussi (molette, glisser de la barre) : le numéro et la vignette suivent en direct.
        UpdateVisiblePage();
    }

    /// <summary>
    /// Page visible : celle qui occupe le premier quart de l'écran ; tout en bas du document, la dernière page (trop
    /// courte, elle n'atteindrait jamais ce repère).
    /// </summary>
    private void UpdateVisiblePage()
    {
        int? visible = null;
        if (Scroller.ScrollableHeight > 0 && Scroller.VerticalOffset >= Scroller.ScrollableHeight - ScrollTolerance)
        {
            visible = ViewModel.Pages.Count - 1;
        }
        else
        {
            // Deux pages côte à côte : la première de la rangée (la plus petite) est la page visible.
            var probe = Scroller.ViewportHeight / 4;
            foreach (var (element, index) in _realized)
            {
                var top = element.TransformToVisual(Scroller).TransformPoint(default).Y;
                if (top <= probe && top + element.ActualHeight + PageSpacing > probe && (visible is null || index < visible))
                {
                    visible = index;
                }
            }
        }

        if (visible is { } page && page >= 0 && ViewModel.CurrentPageNumber != page + 1)
        {
            ViewModel.CurrentPageNumber = page + 1;
        }
    }

    private void OnScrollerPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if ((e.KeyModifiers & VirtualKeyModifiers.Control) == 0 || !ViewModel.HasDocument)
        {
            return;
        }

        var delta = e.GetCurrentPoint(Scroller).Properties.MouseWheelDelta;
        var command = delta > 0 ? ViewModel.ZoomInCommand : ViewModel.ZoomOutCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        e.Handled = true;
    }

    private void OnPageBoxValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsNaN(args.NewValue))
        {
            sender.Value = ViewModel.CurrentPageNumber;
            return;
        }

        var number = (int)Math.Round(args.NewValue);
        if (number != ViewModel.CurrentPageNumber)
        {
            ViewModel.GoToPage(number);
        }

        // Numéro hors du document (ou aucun document) : la case reprend la page affichée.
        if ((int)Math.Round(sender.Value) != ViewModel.CurrentPageNumber)
        {
            sender.Value = ViewModel.CurrentPageNumber;
        }
    }

    private void OnZoomPresetClick(object sender, RoutedEventArgs e) =>
        ViewModel.Zoom = UiHelpers.ParseZoom((sender as FrameworkElement)?.Tag);

    private void OnFullScreenClick(object sender, RoutedEventArgs e) => App.Current.MainWindow?.ToggleFullScreen();

    private async void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await Dialogs.ShowSettingsAsync(Settings);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Réglages interrompus");
        }
    }

    /// <summary>Bouton « Idée ou bug » : formulaire, puis page GitHub d'une nouvelle issue dans le navigateur.</summary>
    /// <summary>Accueil : un document récent s'ouvre dans cet onglet, à la page où on l'avait laissé.</summary>
    private async void OnRecentFileClick(object sender, ItemClickEventArgs e)
    {
        try
        {
            if (e.ClickedItem is RecentFileViewModel file)
            {
                await Workspace.OpenRecentCommand.ExecuteAsync(file);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ouverture d'un document récent interrompue");
        }
    }

    private async void OnFeedbackClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await App.Current.Services.GetRequiredService<FeedbackSender>().RunAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Formulaire « idée ou bug » interrompu");
        }
    }
}
