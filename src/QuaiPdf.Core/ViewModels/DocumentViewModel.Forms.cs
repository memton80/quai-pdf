using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using QuaiPdf.Core.Pdf;

namespace QuaiPdf.Core.ViewModels;

/// <summary>
/// Un champ dans le volet « Formulaire » : son libellé et un contrôle selon sa sorte. Une valeur changée est écrite
/// dans le document aussitôt (modification annulable comme les autres) ; un champ qui prend le focus est montré sur sa
/// page.
/// </summary>
public sealed partial class FormFieldViewModel : ObservableObject
{
    private readonly DocumentViewModel _owner;
    private bool _loading;

    internal FormFieldViewModel(DocumentViewModel owner, PdfFormField field)
    {
        _owner = owner;
        Field = field;
        Load(field, enabled: true);
    }

    public PdfFormField Field { get; private set; }

    public string Name => Field.Name;

    public string Label => Field.Label;

    public PdfFieldKind Kind => Field.Kind;

    public bool IsMultiline => Field.IsMultiline;

    public bool IsPassword => Field.IsPassword;

    public int MaxLength => Field.MaxLength;

    /// <summary>Textes des choix (listes, boutons radio).</summary>
    public IReadOnlyList<string> Choices => [.. Field.Options.Select(o => o.Display)];

    /// <summary>Le champ peut être rempli (document modifiable, champ que son auteur n'a pas figé).</summary>
    [ObservableProperty]
    public partial bool IsEnabled { get; private set; }

    /// <summary>Texte d'un champ texte.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>Case cochée.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    /// <summary>Choix d'une liste ou d'un groupe de boutons radio : son rang dans <see cref="Choices"/>, ou -1.</summary>
    [ObservableProperty]
    public partial int SelectedIndex { get; set; } = -1;

    /// <summary>Montre le champ sur sa page (quand son contrôle prend le focus).</summary>
    public void Reveal() => _owner.RevealField(Field);

    /// <summary>Nouvelle lecture du champ (après une modification) : les contrôles suivent sans rien réécrire.</summary>
    internal void Load(PdfFormField field, bool enabled)
    {
        _loading = true;
        try
        {
            Field = field;
            // Un champ « mot de passe » n'est ni montré en clair ni rempli ici.
            IsEnabled = enabled && !field.IsReadOnly && !field.IsPassword;
            Text = field.Kind != PdfFieldKind.Text ? string.Empty
                : field.IsPassword ? new string('\u2022', field.Value.Length)
                : field.Value;
            IsChecked = field.Kind == PdfFieldKind.CheckBox && field.Value.Length > 0;
            OnPropertyChanged(nameof(Choices));
            SelectedIndex = field.Options.ToList().FindIndex(o => o.Export == field.Value);
            OnPropertyChanged(nameof(Label));
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnTextChanged(string value) => Write(value);

    partial void OnIsCheckedChanged(bool value) => Write(value ? Field.Options.FirstOrDefault()?.Export ?? "Yes" : string.Empty);

    partial void OnSelectedIndexChanged(int value) =>
        Write(value >= 0 && value < Field.Options.Count ? Field.Options[value].Export : string.Empty);

    private void Write(string value)
    {
        if (!_loading && IsEnabled && value != Field.Value)
        {
            _ = _owner.SetFieldValueAsync(this, value);
        }
    }
}

/// <summary>Volet « Formulaire » : les champs du document, à remplir.</summary>
public sealed partial class DocumentViewModel
{
    private readonly SemaphoreSlim _formWrites = new(1, 1);

    /// <summary>Champs du document (volet « Formulaire »), lus par <see cref="RefreshFormAsync"/>.</summary>
    public ObservableCollection<FormFieldViewModel> FormFields { get; } = [];

    /// <summary>Le document a des champs à remplir.</summary>
    [ObservableProperty]
    public partial bool HasFormFields { get; private set; }

    /// <summary>Relit les champs du document affiché (à l'ouverture du volet, puis après chaque modification).</summary>
    public async Task RefreshFormAsync()
    {
        var content = Content;
        if (content is null)
        {
            FormFields.Clear();
            HasFormFields = false;
            return;
        }

        IReadOnlyList<PdfFormField> fields;
        try
        {
            fields = await Task.Run(() => PdfForms.Read(content));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Document protégé ou que PDFsharp ne sait pas lire : pas de formulaire à remplir ici.
            _logger.LogInformation("Formulaire du document non lu ({Error})", ex.GetType().Name);
            fields = [];
        }

        // Le document a pu changer pendant la lecture : la plus récente demande l'emporte.
        if (!ReferenceEquals(content, Content))
        {
            return;
        }

        // Mêmes champs qu'avant (une valeur a changé) : les contrôles sont mis à jour sur place, le focus reste.
        if (fields.Count == FormFields.Count && fields.Select(f => f.Name).SequenceEqual(FormFields.Select(f => f.Name)))
        {
            for (var i = 0; i < fields.Count; i++)
            {
                FormFields[i].Load(fields[i], CanEdit);
            }
        }
        else
        {
            FormFields.Clear();
            foreach (var field in fields)
            {
                var item = new FormFieldViewModel(this, field);
                item.Load(field, CanEdit);
                FormFields.Add(item);
            }
        }

        HasFormFields = FormFields.Count > 0;
    }

    /// <summary>
    /// Écrit la valeur d'un champ dans le document (modification annulable), puis relit le formulaire. Les valeurs
    /// changées coup sur coup (une case cochée pendant qu'un texte s'écrit) attendent leur tour : aucune ne se perd.
    /// </summary>
    internal async Task SetFieldValueAsync(FormFieldViewModel field, string value)
    {
        var name = field.Name;
        await _formWrites.WaitAsync();
        try
        {
            // Une autre opération (enregistrement, rotation…) peut être en cours : on l'attend un peu.
            for (var waited = 0; IsBusy && waited < 200; waited++)
            {
                await Task.Delay(50);
            }

            var selection = SelectedIndices;
            if (!await ApplyAsync(content => PdfForms.SetValue(content, name, value), _ => selection, scrollToSelection: false))
            {
                // Refusé ou en échec : le contrôle reprend la valeur du document.
                field.Load(field.Field, CanEdit);
                return;
            }
        }
        finally
        {
            _formWrites.Release();
        }

        _logger.LogInformation("Champ de formulaire rempli");
        await RefreshFormAsync();
    }

    /// <summary>Montre un champ sur sa page.</summary>
    internal void RevealField(PdfFormField field)
    {
        if (field.Page < 0 || field.Page >= PageCount)
        {
            return;
        }

        CurrentPageNumber = field.Page + 1;
        RevealRequested?.Invoke(this, new RevealRequestedEventArgs(field.Page, field.Area ?? new Pdf.Text.PdfRect(0, 0, 0, 0)));
    }
}
