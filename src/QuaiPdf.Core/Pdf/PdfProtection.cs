using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace QuaiPdf.Core.Pdf;

/// <summary>
/// Protection par mot de passe, toujours sur demande explicite et dans une copie : <see cref="Protect"/> chiffre un
/// contenu (AES-256, le plus solide des chiffrements du PDF) ; <see cref="RemoveProtection"/> le déchiffre, avec le mot
/// de passe du propriétaire. Le mot de passe n'est jamais gardé ni journalisé.
/// </summary>
public static class PdfProtection
{
    public const int MinPasswordLength = 4;

    /// <summary>
    /// Copie chiffrée : il faudra ce mot de passe pour l'ouvrir. Le même mot de passe protège aussi la modification :
    /// avec lui, la protection pourra être retirée plus tard.
    /// </summary>
    public static byte[] Protect(byte[] content, string password)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length < MinPasswordLength)
        {
            throw new ArgumentException("Mot de passe trop court.", nameof(password));
        }

        return PdfOperations.Transform(content, document =>
        {
            document.SecuritySettings.UserPassword = password;
            document.SecuritySettings.OwnerPassword = password;
            document.SecurityHandler.SetEncryptionToV5();
        });
    }

    /// <summary>Copie sans protection d'un contenu chiffré ou protégé contre la modification.</summary>
    /// <exception cref="PdfFileException">
    /// Mot de passe faux (<see cref="PdfProblem.Protected"/>), ou mot de passe d'ouverture seulement
    /// (<see cref="PdfProblem.OwnerPasswordNeeded"/>).
    /// </exception>
    public static byte[] RemoveProtection(byte[] content, string password)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(password);
        PdfDocument document;
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            document = PdfReader.Open(stream, password, PdfDocumentOpenMode.Modify);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw OpensWith(content, password)
                ? new PdfFileException(PdfProblem.OwnerPasswordNeeded, "Il faut le mot de passe du propriétaire.", ex)
                : new PdfFileException(PdfProblem.Protected, "Mot de passe incorrect.", ex);
        }

        using (document)
        {
            document.SecurityHandler.SetEncryptionToNoneAndResetPasswords();
            using var output = new MemoryStream();
            PdfOrphanPages.Detach(document);
            document.Save(output, false);
            return output.ToArray();
        }
    }

    /// <summary>Le mot de passe ouvre-t-il le document (en lecture) ?</summary>
    private static bool OpensWith(byte[] content, string password)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var document = PdfReader.Open(stream, password, PdfDocumentOpenMode.Import);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }
}
