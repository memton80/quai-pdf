using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using QuaiPdf.Core.Pdf;
using QuaiPdf.Core.ViewModels;

namespace QuaiPdf.App.Views;

/// <summary>Volet « Formulaire » : le contrôle de chaque champ selon sa sorte (texte, case, liste, boutons radio).</summary>
public sealed partial class FormFieldTemplateSelector : DataTemplateSelector
{
    public DataTemplate? TextTemplate { get; set; }

    public DataTemplate? CheckBoxTemplate { get; set; }

    public DataTemplate? ChoiceTemplate { get; set; }

    public DataTemplate? RadioTemplate { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => (item as FormFieldViewModel)?.Kind switch
    {
        PdfFieldKind.CheckBox => CheckBoxTemplate,
        PdfFieldKind.Radio => RadioTemplate,
        PdfFieldKind.ComboBox or PdfFieldKind.ListBox => ChoiceTemplate,
        _ => TextTemplate,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
