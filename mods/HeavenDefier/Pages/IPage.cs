using System.Reflection;
using Meridian.UI;

namespace HeavenDefier.Pages;

/// <summary>
/// A Heaven Defier page. Add one by creating a class that implements this interface: it is found
/// and registered automatically, in <see cref="Order"/> order (Character 10, Cultivation 20,
/// Dao 30, Arts 40, Professions 50, Minigames 60, Body 15...).
/// </summary>
internal interface IPage
{
    int Order { get; }
    string Id { get; }
    string Title { get; }
    string Subtitle { get; }
    void Build(PageBuilder page);
}

internal static class PageRegistry
{
    public static void Register()
    {
        IEnumerable<IPage> pages = Assembly.GetExecutingAssembly().GetTypes()
            .Where(t => typeof(IPage).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
            .Select(t => (IPage)Activator.CreateInstance(t)!)
            .OrderBy(p => p.Order);
        foreach (IPage page in pages)
            Ui.AddPage(page.Id, page.Title, HeavenDefierMod.Group, page.Build, page.Subtitle);
    }
}
