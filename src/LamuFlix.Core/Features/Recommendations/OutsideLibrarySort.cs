using Ardalis.SmartEnum;

namespace LamuFlix.Core.Features.Recommendations;

public sealed class OutsideLibrarySort : SmartEnum<OutsideLibrarySort, int>
{
    public static readonly OutsideLibrarySort Match = new("match", 0);
    public static readonly OutsideLibrarySort Title = new("title", 1);
    public static readonly OutsideLibrarySort Year = new("year", 2);

    private OutsideLibrarySort(string name, int value)
        : base(name, value)
    {
    }
}
