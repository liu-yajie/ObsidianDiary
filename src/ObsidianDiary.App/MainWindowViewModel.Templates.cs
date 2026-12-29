using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class MainWindowViewModel
{
    public void SetTemplateMembership(DiaryModuleViewModel module, bool included)
    {
        if (module.IsPreamble || module.IsQuickThoughts || !HasVault)
        {
            return;
        }

        var settings = _services.Settings.Clone();
        if (included)
        {
            AddHeadingAndAncestors(settings.Template, module);
        }
        else
        {
            RemoveTemplateHeading(settings.Template, module);
        }

        _services.SaveSettings(settings);
    }

    public bool IsInTemplate(DiaryModuleViewModel module) =>
        _services.Settings.Template.Any(item =>
            item.Level == module.Level
            && string.Equals(item.Text, module.Title, StringComparison.Ordinal));


    private static void RemoveTemplateHeading(
        ICollection<TemplateHeading> template,
        DiaryModuleViewModel module)
    {
        var list = template.ToList();
        var index = list.FindIndex(item =>
            item.Level == module.Level
            && string.Equals(item.Text, module.Title, StringComparison.Ordinal));
        if (index < 0)
        {
            return;
        }

        var removeThrough = list.FindIndex(index + 1, item => item.Level <= module.Level);
        if (removeThrough < 0)
        {
            removeThrough = list.Count;
        }
        for (var current = removeThrough - 1; current >= index; current--)
        {
            list.RemoveAt(current);
        }
        template.Clear();
        foreach (var item in list)
        {
            template.Add(item);
        }
    }

    private void AddHeadingAndAncestors(
        ICollection<TemplateHeading> template,
        DiaryModuleViewModel module)
    {
        var path = BuildHeadingPath(module);
        var list = template.ToList();
        for (var pathIndex = 0; pathIndex < path.Count; pathIndex++)
        {
            var heading = path[pathIndex];
            var existingIndex = list.FindIndex(item =>
                item.Level == heading.Level
                && string.Equals(item.Text, heading.Text, StringComparison.Ordinal));
            if (existingIndex >= 0)
            {
                continue;
            }

            var parentIndex = -1;
            if (pathIndex > 0)
            {
                var parent = path[pathIndex - 1];
                parentIndex = list.FindIndex(item =>
                    item.Level == parent.Level
                    && string.Equals(item.Text, parent.Text, StringComparison.Ordinal));
            }

            var insertAt = parentIndex >= 0
                ? FindEndOfTemplateSubtree(list, parentIndex)
                : list.FindIndex(item =>
                    item.Level == 2
                    && string.Equals(
                        item.Text,
                        _services.Settings.QuickThoughtsHeading,
                        StringComparison.Ordinal));
            if (insertAt < 0)
            {
                insertAt = list.Count;
            }
            list.Insert(insertAt, heading);
        }

        template.Clear();
        foreach (var item in list)
        {
            template.Add(item);
        }
    }

    private List<TemplateHeading> BuildHeadingPath(DiaryModuleViewModel module)
    {
        var moduleIndex = Modules.IndexOf(module);
        if (moduleIndex < 0)
        {
            return [new TemplateHeading(module.Level, module.Title)];
        }

        var path = new List<DiaryModuleViewModel> { module };
        var currentLevel = module.Level;
        for (var index = moduleIndex - 1; index >= 0 && currentLevel > 2; index--)
        {
            var candidate = Modules[index];
            if (candidate.IsPreamble || candidate.Level >= currentLevel)
            {
                continue;
            }
            path.Add(candidate);
            currentLevel = candidate.Level;
        }
        path.Reverse();
        return path
            .Select(item => new TemplateHeading(item.Level, item.Title))
            .ToList();
    }

    private static int FindEndOfTemplateSubtree(
        IReadOnlyList<TemplateHeading> template,
        int headingIndex)
    {
        var level = template[headingIndex].Level;
        for (var index = headingIndex + 1; index < template.Count; index++)
        {
            if (template[index].Level <= level)
            {
                return index;
            }
        }
        return template.Count;
    }
}
