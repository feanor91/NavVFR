using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using VFRNav.Core.Localization;

namespace VFRNav.App;

// ---------- Aide : guide utilisateur (dossier docs, à côté de l'exécutable) et page des données du SIA ----------
public partial class MainWindow
{
    private const string SiaDataUrl =
        "https://www.sia.aviation-civile.gouv.fr/produits-numeriques-en-libre-disposition/les-bases-de-donnees-sia.html";

    private void Guide_Click(object sender, RoutedEventArgs e) => OpenGuide();

    private void SiaPage_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(SiaDataUrl) { UseShellExecute = true });

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F1) { OpenGuide(); e.Handled = true; }
        base.OnPreviewKeyDown(e);
    }

    private void OpenGuide()
    {
        string language = Loc.FormatCulture.TwoLetterISOLanguageName == "en" ? "en" : "fr";
        string path = Path.Combine(AppContext.BaseDirectory, "docs", $"guide.{language}.html");
        if (File.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        else MessageBox.Show(this, Loc.F("Aide_Guide_introuvable", path), Title);
    }
}
