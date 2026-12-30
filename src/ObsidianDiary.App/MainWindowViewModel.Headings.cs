namespace ObsidianDiary.App;

internal sealed partial class MainWindowViewModel
{
    public IReadOnlyList<DiaryModuleViewModel> GetHeadingSiblings(
        DiaryModuleViewModel module)
    {
        if (!IsMovableHeading(module))
        {
            return [];
        }
        var parent = FindParentModule(module);
        return Modules
            .Where(IsMovableHeading)
            .Where(candidate => candidate.Level == module.Level)
            .Where(candidate => ReferenceEquals(FindParentModule(candidate), parent))
            .ToList();
    }

    public bool CanMoveHeading(DiaryModuleViewModel module, int siblingOffset)
    {
        var siblings = GetHeadingSiblings(module);
        var index = siblings.ToList().IndexOf(module);
        var target = index + siblingOffset;
        return index >= 0 && target >= 0 && target < siblings.Count;
    }

    private static bool IsMovableHeading(DiaryModuleViewModel module) =>
        !module.IsPreamble && !module.IsQuickThoughts;

    private DiaryModuleViewModel? FindParentModule(DiaryModuleViewModel module)
    {
        var moduleIndex = Modules.IndexOf(module);
        if (moduleIndex <= 0)
        {
            return null;
        }
        for (var index = moduleIndex - 1; index >= 0; index--)
        {
            var candidate = Modules[index];
            if (!candidate.IsPreamble && candidate.Level < module.Level)
            {
                return candidate;
            }
        }
        return null;
    }
}
