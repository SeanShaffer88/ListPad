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

    public async Task<PadList> CreateFromTemplateAsync(ListTemplate template)
    {
        var list = new PadList
        {
            Title = template.Title,
            Description = template.Description,
            Tags = TagSet.Normalize(template.Tags),
        };
        await _data.SaveListAsync(list);
        var order = 0;
        foreach (var t in template.Items)
        {
            var item = new ListItem
            {
                ListId = list.Id,
                Text = t.Text,
                IsChecked = false,
                SortOrder = order++,
                Priority = t.Priority,
                Tags = TagSet.Normalize(t.Tags),
            };
            await _data.SaveItemAsync(item);
            list.Items.Add(item);
        }
        return list;
    }
}
