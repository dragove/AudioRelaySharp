using AwAUI.UI;

namespace Relay;

internal sealed class ThemePicker(Func<string, string> translate, StudioMotion motion)
{
    static Div D(string cls, params Node?[] nodes) => new() { Class = cls, Children = new NodeList(nodes.AsSpan()) };
    Text T(string name, string cls) => new(translate(name)) { Class = cls };

    public Button Toggle(string title, bool on, Action<bool> change)
    {
        var toggle = new Button
        {
            Class = on ? "toggle short checked" : "toggle short",
            Role = Role.Switch,
            AriaLabel = translate(title),
            Children = [T(title, "strong"), D("track",D("knob"))],
            OnClick = _ => change(!on)
        };
        toggle.Attributes["aria-checked"] = on ? "true" : "false";
        return toggle;
    }

    public static int Columns(double width) => width switch
    {
        >= 706 => 6,
        > 0 and < 355 => 2,
        _ => 3
    };

    public Div Gallery(int columns, Action<string> choose, Action<bool> setDark)
    {
        var grid = D("palettes");
        grid.Role = Role.Group;
        grid.AriaLabel = translate("主题颜色");
        for (int i = 0; i < StudioTheme.All.Length; i += columns)
        {
            var row = D("palette-row");
            foreach (var theme in StudioTheme.All.Slice(i, Math.Min(columns, StudioTheme.All.Length - i)))
                row.Children.Add(Tile(theme, choose));
            grid.Children.Add(row);
        }
        return D("col gallery", D("split", T("主题颜色", "h2"), Toggle("深色模式", motion.Dark, setDark)), grid);
    }

    Button Tile(StudioTheme item, Action<string> choose)
    {
        bool active = item == motion.Theme;
        var tile = new Button
        {
            Key = item.Key,
            Class = "swatch tile-" + item.Key + (active ? " selected" : ""),
            Role = Role.Radio,
            AriaLabel = translate(item.Name),
            Children = [
                D("swatch-label", T(item.Name, "strong"), D("swatch-badge", D("swatch-tick"))),
                motion.Preview(item)
            ],
            OnClick = _ => { if (!active) choose(item.Key); }
        };
        tile.Attributes["aria-checked"] = active ? "true" : "false";
        return tile;
    }
}
