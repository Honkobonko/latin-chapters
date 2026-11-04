using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Tesseract;

namespace LateinTool;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<VocabRow> _vocabRows = new();
    private string? _loadedImagePath;
    private int _rotationAngle;
    private TextBox? _lastFocusedTextBox;
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public MainWindow()
    {
        InitializeComponent();
        icVocab.ItemsSource = _vocabRows;
    }

    private string GenerateId(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var normalized = name.ToLowerInvariant()
            .Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("ß", "ss");
        var sb = new StringBuilder();
        foreach (var c in normalized)
        {
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (c == ' ' || c == '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }

    private void TxtKapitelName_TextChanged(object sender, TextChangedEventArgs e)
    {
        lblKapitelId.Text = GenerateId(txtKapitelName.Text);
    }

    private void BtnLoadImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Bilder|*.png;*.jpg;*.jpeg;*.bmp;*.tiff;*.tif|Alle Dateien|*.*",
            Title = "Foto der Vokabelliste laden"
        };
        if (dlg.ShowDialog() == true)
            LoadImage(dlg.FileName);
    }

    private void LoadImage(string path)
    {
        _loadedImagePath = path;
        _rotationAngle = 0;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri(path);
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        imgPreview.Source = bmp;
        imgPreview.LayoutTransform = Transform.Identity;
        lblDropHint.Visibility = Visibility.Collapsed;
        btnOcr.IsEnabled = true;
        lblOcrStatus.Text = "";
    }

    private void BtnRotateLeft_Click(object sender, RoutedEventArgs e)
    {
        _rotationAngle = (_rotationAngle - 90 + 360) % 360;
        imgPreview.LayoutTransform = new RotateTransform(_rotationAngle);
    }

    private void BtnRotateRight_Click(object sender, RoutedEventArgs e)
    {
        _rotationAngle = (_rotationAngle + 90) % 360;
        imgPreview.LayoutTransform = new RotateTransform(_rotationAngle);
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        if (files.Length > 0)
            LoadImage(files[0]);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control) return;

        double delta = 0;
        if (e.Key == Key.OemPlus || e.Key == Key.Add) delta = 0.1;
        else if (e.Key == Key.OemMinus || e.Key == Key.Subtract) delta = -0.1;
        else if (e.Key == Key.D0 || e.Key == Key.NumPad0) { uiScale.ScaleX = 1; uiScale.ScaleY = 1; e.Handled = true; return; }

        if (delta == 0) return;
        e.Handled = true;
        var newScale = Math.Clamp(uiScale.ScaleX + delta, 0.5, 3.0);
        uiScale.ScaleX = newScale;
        uiScale.ScaleY = newScale;
    }

private async void BtnOcr_Click(object sender, RoutedEventArgs e)
    {
        if (_loadedImagePath == null) return;

        btnOcr.IsEnabled = false;
        lblOcrStatus.Text = "OCR läuft...";

        var imagePath = _loadedImagePath;
        var tessDataPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tessdata");
        var angle = _rotationAngle;

        var text = await Task.Run(() =>
        {
            using var engine = new TesseractEngine(tessDataPath, "deu+lat", EngineMode.Default);
            using var img = Pix.LoadFromFile(imagePath);
            Pix rotated;
            if (angle == 180)
            {
                var tmp = img.Rotate90(1);
                rotated = tmp.Rotate90(1);
                tmp.Dispose();
            }
            else
            {
                rotated = angle switch
                {
                    90 => img.Rotate90(1),
                    270 => img.Rotate90(-1),
                    _ => img.Clone()
                };
            }
            using var page = engine.Process(rotated);
            var result = page.GetText();
            rotated.Dispose();
            return result;
        });

        txtOcrResult.Text = text;
        lblOcrStatus.Text = "Fertig — Text oben markieren und rechts einfügen.";
        btnOcr.IsEnabled = true;
    }

    private void TextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb)
            _lastFocusedTextBox = tb;
    }

    private void BtnInsertChar_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || _lastFocusedTextBox == null) return;
        var ch = btn.Content?.ToString() ?? "";
        var tb = _lastFocusedTextBox;
        var pos = tb.CaretIndex;
        tb.Text = tb.Text.Insert(pos, ch);
        tb.CaretIndex = pos + ch.Length;
        tb.Focus();
    }

    private void BtnAddRow_Click(object sender, RoutedEventArgs e)
    {
        _vocabRows.Add(new VocabRow());
    }

    private VocabRow? FindParentRow(object sender)
    {
        if (sender is not FrameworkElement element) return null;
        var ctx = element.DataContext;
        if (ctx is VocabRow row) return row;
        if (ctx is StringValue sv)
        {
            foreach (var r in _vocabRows)
            {
                if (r.LateinValues.Contains(sv) || r.DeutschValues.Contains(sv))
                    return r;
            }
        }
        return null;
    }

    private void BtnAddLatein_Click(object sender, RoutedEventArgs e)
    {
        var row = FindParentRow(sender);
        row?.LateinValues.Add(new StringValue());
    }

    private void BtnRemoveLatein_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement el || el.DataContext is not StringValue sv) return;
        var row = FindParentRow(sender);
        if (row != null && row.LateinValues.Count > 1)
            row.LateinValues.Remove(sv);
    }

    private void BtnAddDeutsch_Click(object sender, RoutedEventArgs e)
    {
        var row = FindParentRow(sender);
        row?.DeutschValues.Add(new StringValue());
    }

    private void BtnRemoveDeutsch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement el || el.DataContext is not StringValue sv) return;
        var row = FindParentRow(sender);
        if (row != null && row.DeutschValues.Count > 1)
            row.DeutschValues.Remove(sv);
    }

    private void BtnDeleteVocab_Click(object sender, RoutedEventArgs e)
    {
        var row = FindParentRow(sender);
        if (row != null)
            _vocabRows.Remove(row);
    }

    private List<VocabExport> BuildExportList()
    {
        return _vocabRows
            .Where(r => r.LateinValues.Any(v => !string.IsNullOrWhiteSpace(v.Value))
                     || r.DeutschValues.Any(v => !string.IsNullOrWhiteSpace(v.Value)))
            .Select(r => new VocabExport
            {
                latein = string.Join(", ", r.LateinValues
                    .Select(v => v.Value?.Trim())
                    .Where(v => !string.IsNullOrEmpty(v))),
                lateinHinweis = r.LateinHinweis?.Trim() ?? "",
                deutsch = string.Join(", ", r.DeutschValues
                    .Select(v => v.Value?.Trim())
                    .Where(v => !string.IsNullOrEmpty(v))),
                deutschHinweis = r.DeutschHinweis?.Trim() ?? ""
            })
            .ToList();
    }

    private string BuildJson()
    {
        return JsonSerializer.Serialize(BuildExportList(), JsonOpts);
    }

    private void BtnCopyJson_Click(object sender, RoutedEventArgs e)
    {
        var json = BuildJson();
        Clipboard.SetText(json);
        MessageBox.Show($"{BuildExportList().Count} Vokabeln als JSON in die Zwischenablage kopiert.",
            "Kopiert", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnSaveJson_Click(object sender, RoutedEventArgs e)
    {
        var id = GenerateId(txtKapitelName.Text);
        var defaultName = string.IsNullOrEmpty(id) ? "kapitel.json" : $"{id}.json";

        var dlg = new SaveFileDialog
        {
            Filter = "JSON|*.json",
            FileName = defaultName,
            Title = "Kapitel-JSON speichern"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, BuildJson(), Encoding.UTF8);
            MessageBox.Show($"Gespeichert: {dlg.FileName}", "Gespeichert",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnUpdateIndex_Click(object sender, RoutedEventArgs e)
    {
        var name = txtKapitelName.Text.Trim();
        var id = GenerateId(name);
        if (string.IsNullOrEmpty(id))
        {
            MessageBox.Show("Bitte zuerst einen Kapitelname eingeben.", "Fehler",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dlg = new OpenFileDialog
        {
            Filter = "index.json|index.json|JSON|*.json",
            Title = "index.json auswählen"
        };
        if (dlg.ShowDialog() != true) return;

        var indexPath = dlg.FileName;
        IndexFile index;
        try
        {
            var content = File.ReadAllText(indexPath, Encoding.UTF8);
            index = JsonSerializer.Deserialize<IndexFile>(content) ?? new IndexFile();
        }
        catch
        {
            index = new IndexFile();
        }

        var datei = $"{id}.json";
        var existing = index.kapitel.FindIndex(k => k.id == id);
        var entry = new KapitelEntry { id = id, name = name, datei = datei };

        if (existing >= 0)
            index.kapitel[existing] = entry;
        else
            index.kapitel.Add(entry);

        File.WriteAllText(indexPath, JsonSerializer.Serialize(index, JsonOpts), Encoding.UTF8);
        MessageBox.Show($"index.json aktualisiert: {name} ({datei})", "Aktualisiert",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }
}

public class StringValue : INotifyPropertyChanged
{
    private string _value = "";
    public string Value
    {
        get => _value;
        set { _value = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class VocabRow : INotifyPropertyChanged
{
    private string _lateinHinweis = "";
    private string _deutschHinweis = "";

    public ObservableCollection<StringValue> LateinValues { get; } = new() { new StringValue() };
    public ObservableCollection<StringValue> DeutschValues { get; } = new() { new StringValue() };

    public string LateinHinweis
    {
        get => _lateinHinweis;
        set { _lateinHinweis = value; OnPropertyChanged(); }
    }

    public string DeutschHinweis
    {
        get => _deutschHinweis;
        set { _deutschHinweis = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class VocabExport
{
    public string latein { get; set; } = "";
    public string lateinHinweis { get; set; } = "";
    public string deutsch { get; set; } = "";
    public string deutschHinweis { get; set; } = "";
}

public class KapitelEntry
{
    public string id { get; set; } = "";
    public string name { get; set; } = "";
    public string datei { get; set; } = "";
}

public class IndexFile
{
    public List<KapitelEntry> kapitel { get; set; } = new();
}
