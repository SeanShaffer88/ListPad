using ListPad.Core.Models;
namespace ListPad.Core.Services;

/// <summary>
/// List templates (v0.2.0) as Core operations: snapshot any list as a
/// template, then create a new list from a template in one action. New
/// items start unchecked; tags and priorities carry over.
/// </summary>
public sealed class TemplateService
{
    private readonly IDataService _data;
    public TemplateService(IDataService data) => _data = data;

    public static ListTemplate Snapshot(PadList list, string name) => new()
    {
        Name = string.IsNullOrWhiteSpace(name) ? list.Title : name.Trim(),
        Title = list.Title,
        Description = list.Description,
        Tags = TagSet.Normalize(list.Tags),
        Items = list.Items.OrderBy(i => i.SortOrder).Select(i => new TemplateItem
        {
            Text = i.Text,
            Priority = i.Priority,
            Tags = TagSet.Normalize(i.Tags),
        }).ToList(),
    };

    public async Task<ListTemplate> SaveAsTemplateAsync(PadList list, string name) =>
        await _data.SaveTemplateAsync(Snapshot(list, name));

    /// <summary>Creates a list from a template in ONE transaction:
    /// the list and every item land together or not at all. New items
    /// start unchecked; due dates never ride in from a template.</summary>
    public async Task<PadList> CreateFromTemplateAsync(ListTemplate template)
    {
        var list = new PadList
        {
            Title = template.Title,
            Description = template.Description,
            Tags = TagSet.Normalize(template.Tags),
        };
        var items = template.Items.Select(t => new ListItem
        {
            Text = t.Text,
            IsChecked = false,
            Priority = t.Priority,
            Tags = TagSet.Normalize(t.Tags),
        }).ToList();
        return await _data.CreateListWithItemsAsync(list, items);
    }

    /// <summary>Starts a new run of an existing checklist: same rows,
    /// all unchecked, in one transaction. Due dates are dropped unless
    /// the user explicitly carries them — a new run must not inherit
    /// stale dates by accident. Links are not carried (text rows only,
    /// like templates).</summary>
    public async Task<PadList> StartNewRunAsync(PadList source, bool carryDueDates = false, string? title = null)
    {
        var list = new PadList
        {
            Title = string.IsNullOrWhiteSpace(title) ? source.Title : title.Trim(),
            Description = source.Description,
            CategoryId = source.CategoryId,
            Tags = TagSet.Normalize(source.Tags),
        };
        var items = source.Items.OrderBy(i => i.SortOrder).Select(i => new ListItem
        {
            Text = i.Text,
            IsChecked = false,
            Priority = i.Priority,
            Tags = TagSet.Normalize(i.Tags),
            DueDate = carryDueDates ? i.DueDate : null,
        }).ToList();
        return await _data.CreateListWithItemsAsync(list, items);
    }
}
