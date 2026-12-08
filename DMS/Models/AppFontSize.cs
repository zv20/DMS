namespace DMS.Models;

public static class AppFontSize
{
    public const string Small = "small";
    public const string Default = "default";
    public const string Large = "large";
    public const string ExtraLarge = "extra-large";

    public static string Normalize(string? value) => value switch
    {
        Small => Small,
        Large => Large,
        ExtraLarge => ExtraLarge,
        _ => Default
    };

    public static double Scale(string? value) => Normalize(value) switch
    {
        Small => 12d / 14d,
        Large => 16d / 14d,
        ExtraLarge => 18d / 14d,
        _ => 1d
    };

    public static bool HasChanged(string? selected, string? current)
        => Normalize(selected) != Normalize(current);
}
