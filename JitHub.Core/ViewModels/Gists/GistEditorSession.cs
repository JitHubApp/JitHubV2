using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JitHub.Core.Models.GitHub.Gists;

namespace JitHub.Core.ViewModels.Gists;

public sealed partial class GistEditorSession : ObservableObject
{
    private int _newFileSequence = 1;

    private GistEditorSession(bool isNew)
    {
        IsNew = isNew;
        CanChangeVisibility = isNew;
        Title = isNew ? "New gist" : "Edit gist";
        AddFileCommand = new RelayCommand(AddFile);
        RemoveFileCommand = new RelayCommand(RemoveSelectedFile, () => CanRemoveFile);
    }

    public bool IsNew { get; }

    public bool CanChangeVisibility { get; }

    public string Title { get; }

    public ObservableCollection<GistEditorFileDraft> Files { get; } = [];

    public IRelayCommand AddFileCommand { get; }

    public IRelayCommand RemoveFileCommand { get; }

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsPublic { get; set; }

    [ObservableProperty]
    public partial GistEditorFileDraft? SelectedFile { get; set; }

    public bool CanRemoveFile => Files.Count > 1 && SelectedFile is not null;

    public bool CanSave => Files.Count > 0
        && Files.All(static file => !string.IsNullOrWhiteSpace(file.Filename))
        && Files.Select(static file => file.Filename.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == Files.Count;

    public void CommitDisplayedFile(
        GistEditorFileDraft? displayedFile,
        string filename,
        string content,
        bool commitContent)
    {
        if (displayedFile is null || !Files.Contains(displayedFile))
        {
            return;
        }

        displayedFile.Filename = filename;
        if (commitContent && displayedFile.IsContentAvailable)
        {
            displayedFile.Content = content;
        }
    }

    public static GistEditorSession CreateNew()
    {
        GistEditorSession session = new(isNew: true);
        session.AddFile();
        return session;
    }

    public static GistEditorSession CreateForEdit(GitHubGist gist)
    {
        GistEditorSession session = new(isNew: false)
        {
            Description = gist.Description ?? string.Empty,
            IsPublic = gist.Public
        };
        foreach (GitHubGistFile file in gist.Files.Values.OrderBy(static file => file.Filename, StringComparer.OrdinalIgnoreCase))
        {
            session.AddDraft(new GistEditorFileDraft
            {
                OriginalFilename = file.Filename,
                Filename = file.Filename,
                Content = file.Content ?? string.Empty,
                IsContentAvailable = !file.Truncated && file.Content is not null
            });
        }

        if (session.Files.Count == 0)
        {
            session.AddFile();
        }

        session.SelectedFile = session.Files[0];
        return session;
    }

    public void AddFile()
    {
        string candidate;
        do
        {
            candidate = $"file{_newFileSequence++}.txt";
        }
        while (Files.Any(file => string.Equals(file.Filename, candidate, StringComparison.OrdinalIgnoreCase)));

        GistEditorFileDraft draft = new() { Filename = candidate };
        AddDraft(draft);
        SelectedFile = draft;
        NotifyValidationChanged();
    }

    public void RemoveSelectedFile()
    {
        if (!CanRemoveFile || SelectedFile is null)
        {
            return;
        }

        int index = Files.IndexOf(SelectedFile);
        GistEditorFileDraft removed = SelectedFile;
        removed.PropertyChanged -= Draft_PropertyChanged;
        Files.Remove(removed);
        SelectedFile = Files[Math.Clamp(index, 0, Files.Count - 1)];
        NotifyValidationChanged();
    }

    public GitHubGistCreateRequest BuildCreateRequest() => new()
    {
        Description = Description.Trim(),
        Public = IsPublic,
        Files = Files.ToDictionary(
            static file => file.Filename.Trim(),
            static file => new GitHubGistFileWriteRequest { Content = file.Content },
            StringComparer.OrdinalIgnoreCase)
    };

    public GitHubGistUpdateRequest BuildUpdateRequest(GitHubGist original)
    {
        Dictionary<string, GitHubGistFileUpdateRequest?> files = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> retainedOriginalNames = Files
            .Where(static file => !string.IsNullOrWhiteSpace(file.OriginalFilename))
            .Select(static file => file.OriginalFilename)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (string originalFilename in original.Files.Keys)
        {
            if (!retainedOriginalNames.Contains(originalFilename))
            {
                files[originalFilename] = null;
            }
        }

        foreach (GistEditorFileDraft file in Files)
        {
            string key = string.IsNullOrWhiteSpace(file.OriginalFilename)
                ? file.Filename.Trim()
                : file.OriginalFilename;
            bool isNewFile = string.IsNullOrWhiteSpace(file.OriginalFilename);
            bool contentChanged = isNewFile;
            if (!isNewFile && file.IsContentAvailable)
            {
                contentChanged = !original.Files.TryGetValue(file.OriginalFilename, out GitHubGistFile? originalFile) ||
                    !originalFile.Truncated && !string.Equals(originalFile.Content, file.Content, StringComparison.Ordinal);
            }
            files[key] = new GitHubGistFileUpdateRequest
            {
                Filename = string.Equals(key, file.Filename.Trim(), StringComparison.Ordinal) ? null : file.Filename.Trim(),
                Content = contentChanged ? file.Content : null
            };
        }

        return new GitHubGistUpdateRequest { Description = Description.Trim(), Files = files };
    }

    partial void OnSelectedFileChanged(GistEditorFileDraft? value)
    {
        OnPropertyChanged(nameof(CanRemoveFile));
        RemoveFileCommand.NotifyCanExecuteChanged();
    }

    private void AddDraft(GistEditorFileDraft draft)
    {
        draft.PropertyChanged += Draft_PropertyChanged;
        Files.Add(draft);
    }

    private void Draft_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => NotifyValidationChanged();

    private void NotifyValidationChanged()
    {
        OnPropertyChanged(nameof(CanRemoveFile));
        OnPropertyChanged(nameof(CanSave));
        RemoveFileCommand.NotifyCanExecuteChanged();
    }
}
