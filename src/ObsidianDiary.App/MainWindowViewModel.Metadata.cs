using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class MainWindowViewModel
{
    private string _diaryTitle = string.Empty;
    private string _savedDiaryTitle = string.Empty;
    private int? _rating;
    private bool _metadataSaveFailed;

    public string DiaryTitle
    {
        get => _diaryTitle;
        set => SetProperty(ref _diaryTitle, value ?? string.Empty);
    }

    public int? Rating => _rating;
    public bool HasRating => _rating is not null;
    public string RatingLabel => _rating is { } value ? $"{value}/10" : "未评分";
    public string RatingAccessibleName => $"评分，当前{RatingLabel}";

    public async Task<bool> CommitDiaryTitleAsync()
    {
        if (!HasVault)
        {
            return true;
        }

        var date = SelectedDate;
        var normalized = NormalizeTitleInput(DiaryTitle);
        if (string.Equals(normalized, _savedDiaryTitle, StringComparison.Ordinal))
        {
            if (!string.Equals(DiaryTitle, normalized, StringComparison.Ordinal))
            {
                DiaryTitle = normalized;
            }
            return true;
        }

        await _writeGate.WaitAsync();
        try
        {
            normalized = NormalizeTitleInput(DiaryTitle);
            if (string.Equals(normalized, _savedDiaryTitle, StringComparison.Ordinal))
            {
                if (!string.Equals(DiaryTitle, normalized, StringComparison.Ordinal))
                {
                    DiaryTitle = normalized;
                }
                return true;
            }

            var submitted = normalized;
            var snapshot = await _services.Diary.ReplaceTitleAsync(
                date,
                submitted.Length == 0 ? null : submitted,
                _workingContent);
            if (date == SelectedDate)
            {
                _workingContent = snapshot.Content;
                _savedDiaryTitle = snapshot.Metadata.Title ?? string.Empty;
                if (string.Equals(
                        NormalizeTitleInput(DiaryTitle),
                        submitted,
                        StringComparison.Ordinal))
                {
                    DiaryTitle = _savedDiaryTitle;
                }
                _metadataSaveFailed = false;
                ClearErrorWhenAllModulesSaved();
            }
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary name failed");
            _metadataSaveFailed = true;
            ShowError(exception.Message, CommitDiaryTitleAsync);
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<bool> SetRatingAsync(int? rating)
    {
        if (rating is < DiaryMetadataMarkdown.MinimumRating
            or > DiaryMetadataMarkdown.MaximumRating)
        {
            ShowError("评分必须是 1～10 的整数。");
            return false;
        }

        var date = SelectedDate;
        await _writeGate.WaitAsync();
        try
        {
            var snapshot = await _services.Diary.ReplaceRatingAsync(
                date,
                rating,
                _workingContent);
            if (date == SelectedDate)
            {
                _workingContent = snapshot.Content;
                SetRatingValue(snapshot.Metadata.Rating);
                _metadataSaveFailed = false;
                ClearErrorWhenAllModulesSaved();
            }
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary rating failed");
            _metadataSaveFailed = true;
            ShowError(exception.Message, () => SetRatingAsync(rating));
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private void ApplyMetadata(DiaryMetadata metadata)
    {
        _savedDiaryTitle = metadata.Title ?? string.Empty;
        DiaryTitle = _savedDiaryTitle;
        SetRatingValue(metadata.Rating);
    }

    private void SetRatingValue(int? value)
    {
        if (_rating == value)
        {
            return;
        }
        _rating = value;
        OnPropertyChanged(nameof(Rating));
        OnPropertyChanged(nameof(HasRating));
        OnPropertyChanged(nameof(RatingLabel));
        OnPropertyChanged(nameof(RatingAccessibleName));
    }

    private static string NormalizeTitleInput(string? value) =>
        (value ?? string.Empty).Trim();
}
