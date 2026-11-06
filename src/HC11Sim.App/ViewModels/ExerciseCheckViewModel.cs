using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HC11Sim.Core.Checking;

namespace HC11Sim.App.ViewModels;

/// <summary>One line of an exercise check report.</summary>
public sealed record CheckRowViewModel(string Mark, string Title, string Details, bool IsFail, bool IsPass)
{
    public bool HasDetails => Details.Length > 0;
}

/// <summary>
/// The "Check Exercise" tab: checks the program in the editor against an exercise from an exercise file (JSON), and edits the exercise
/// file. No exercise is built into the app. Only test cases with expected values run here.
/// </summary>
public sealed partial class ExerciseCheckViewModel : ObservableObject
{
    private const string NoFileText = "Open an exercise file (.json), choose the exercise, and select Check.";

    private readonly Func<string> source;
    private readonly List<ExerciseSpec> exercises = new();
    private IExerciseFileStore? store;
    private ExerciseFile? loadedFile;

    /// <summary>The exercise chosen in the picker, or null.</summary>
    public ExerciseSpec? SelectedExercise => SelectedExerciseIndex >= 0 && SelectedExerciseIndex < exercises.Count ? exercises[SelectedExerciseIndex] : null;

    /// <summary>The open exercise file, or null.</summary>
    public ExerciseFile? LoadedFile => loadedFile;

    /// <summary>Raised when the exercise file or the selected exercise changes.</summary>
    public event Action? ExerciseChanged;

    partial void OnSelectedExerciseIndexChanged(int value) => ExerciseChanged?.Invoke();

    public ExerciseCheckViewModel(Func<string> source) => this.source = source;

    /// <summary>Exercise titles for the picker.</summary>
    public ObservableCollection<string> Exercises { get; } = new();

    [ObservableProperty] private int selectedExerciseIndex = -1;
    [ObservableProperty] private string fileText = "No exercise file open.";
    [ObservableProperty] private string summary = NoFileText;
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(CheckCommand))] private bool isChecking;
    [ObservableProperty] private bool hasCases;

    /// <summary>The exercise file's text in the Exercise file editor.</summary>
    [ObservableProperty] private string exerciseFileText = "";

    /// <summary>Result of the last Apply in the Exercise file editor.</summary>
    [ObservableProperty] private string exerciseFileStatus = "Edit the exercise file here, then select Apply. The format is described on the right.";

    /// <summary>Name to suggest when saving the exercise file.</summary>
    public string ExerciseFileName { get; private set; } = "exercise.json";

    /// <summary>The exercise file format reference.</summary>
    public string FormatReference => ExerciseFileFormat.Reference;

    /// <summary>Shown with every result.</summary>
    public string Disclaimer => ExerciseChecker.Disclaimer;

    /// <summary>Uses the text in the Exercise file editor as the open exercise file.</summary>
    [RelayCommand]
    private void ApplyExerciseFile()
    {
        string? keep = SelectedExercise?.Id;
        string? error = Load(ExerciseFileText, null, remember: true, keepEditorText: true);
        if (error != null)
        {
            ExerciseFileStatus = error;
            return;
        }
        if (keep != null)
        {
            int i = exercises.FindIndex(l => l.Id == keep);
            if (i >= 0) SelectedExerciseIndex = i;
        }
        ExerciseFileStatus = $"Applied: {exercises.Count} exercise(s). Select Check on the Check my program tab to use it.";
    }

    /// <summary>Puts a small starter exercise in the editor.</summary>
    [RelayCommand]
    private void NewExerciseFile()
    {
        ExerciseFileText = ExerciseFileFormat.Starter;
        ExerciseFileName = "exercise.json";
        ExerciseFileStatus = "A starter exercise is in the editor. Change it, then select Apply.";
    }

    public ObservableCollection<CheckRowViewModel> Rows { get; } = new();
    public ObservableCollection<CheckRowViewModel> CaseRows { get; } = new();

    /// <summary>Loads the platform's default exercise file, if it has one (called at startup).</summary>
    public async Task LoadDefaultAsync(IExerciseFileStore exerciseStore)
    {
        store = exerciseStore;
        string? json = null;
        try { json = await exerciseStore.LoadDefaultAsync(); }
        catch (Exception) { /* no default exercise file is not an error */ }
        if (json != null) Load(json, null, remember: false);
    }

    /// <summary>Loads an exercise file the user opened. Returns an error message, or null on success.</summary>
    public string? LoadFile(string json, string fileName)
    {
        string? error = Load(json, fileName, remember: true);
        if (error != null)
        {
            Summary = error;
            ExerciseFileText = json;          // so the problem can be fixed in the Exercise file editor
            ExerciseFileStatus = error;
        }
        else ExerciseFileName = fileName;
        return error;
    }

    private string? Load(string json, string? fileName, bool remember, bool keepEditorText = false)
    {
        ExerciseFile file;
        try
        {
            file = ExerciseSpec.LoadFile(json);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException or InvalidOperationException)
        {
            return $"{fileName ?? "The exercise file"} is not a valid exercise file: {ex.Message}";
        }
        if (file.Exercises.Count == 0) return $"{fileName ?? "The exercise file"} contains no exercises.";

        loadedFile = file;
        if (!keepEditorText)
        {
            ExerciseFileText = json;
            ExerciseFileStatus = "Edit the exercise file here, then select Apply. The format is described on the right.";
        }
        exercises.Clear();
        exercises.AddRange(file.Exercises);
        Exercises.Clear();
        foreach (var exercise in exercises) Exercises.Add(exercise.Title.Length > 0 ? exercise.Title : exercise.Id);
        SelectedExerciseIndex = exercises.Count == 1 ? 0 : -1;
        FileText = (file.Title.Length > 0 ? file.Title : fileName ?? "Exercise file") + $": {exercises.Count} exercise(s)";
        Summary = "Choose the exercise and select Check.";
        Rows.Clear();
        CaseRows.Clear();
        HasCases = false;
        if (remember) store?.Remember(json);
        ExerciseChanged?.Invoke();
        return null;
    }

    /// <summary>Selects the exercise whose "detect" pattern matches the program, when no exercise is selected yet.</summary>
    public void SelectFromSource(string text)
    {
        if (SelectedExerciseIndex >= 0) return;
        for (int i = 0; i < exercises.Count; ++i)
        {
            if (exercises[i].Detect is not { Length: > 0 } pattern) continue;
            try
            {
                if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.Multiline, TimeSpan.FromSeconds(1)))
                {
                    SelectedExerciseIndex = i;
                    return;
                }
            }
            catch (ArgumentException) { /* a bad pattern in the exercise file only disables detection */ }
            catch (RegexMatchTimeoutException) { }
        }
    }

    private bool CanCheck() => !IsChecking;

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task Check()
    {
        if (exercises.Count == 0)
        {
            Summary = NoFileText;
            return;
        }
        SelectFromSource(source());
        if (SelectedExerciseIndex < 0)
        {
            Summary = "Choose the exercise first.";
            return;
        }
        IsChecking = true;
        Summary = "Checking...";
        Rows.Clear();
        CaseRows.Clear();
        HasCases = false;
        try
        {
            var spec = exercises[SelectedExerciseIndex];
            string text = source();
            var report = await Task.Run(() => new ExerciseChecker(spec).Check(text, "editor"));

            foreach (var c in report.Checks)
            {
                string mark = c.Status switch { CheckStatus.Pass => "✓", CheckStatus.Fail => "✗", _ => "–" };
                var details = c.Details.Take(8).ToList();
                if (c.Status == CheckStatus.Fail && c.Hint != null) details.Insert(0, "Hint: " + c.Hint);
                Rows.Add(new CheckRowViewModel(mark, c.Title, string.Join("\n", details), c.Status == CheckStatus.Fail, c.Status == CheckStatus.Pass));
            }
            foreach (var c in report.Cases)
                CaseRows.Add(new CheckRowViewModel(c.Passed ? "✓" : "✗", c.Name, c.Detail, !c.Passed, c.Passed));

            HasCases = CaseRows.Count > 0;
            int failed = report.Failed.Count();
            Summary = $"{report.Checks.Count(c => c.Status == CheckStatus.Pass)} of {report.Checks.Count} checks passed; " +
                      (report.Cases.Count == 0 ? "no test case ran." : $"{report.CasesPassed} of {report.Cases.Count} test cases passed.") +
                      (spec.NotChecked is { Length: > 0 } notChecked ? " Not checked here: " + notChecked : "");
        }
        catch (Exception ex)
        {
            Summary = "The check could not run: " + ex.Message;
        }
        finally
        {
            IsChecking = false;
        }
    }
}
