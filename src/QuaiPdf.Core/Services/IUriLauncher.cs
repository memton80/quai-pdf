namespace QuaiPdf.Core.Services;

/// <summary>Ouvre une adresse (page web, courriel) avec l'application choisie dans Windows.</summary>
public interface IUriLauncher
{
    /// <summary>Retourne faux si l'adresse n'a pas pu être ouverte.</summary>
    bool Open(Uri address);
}
