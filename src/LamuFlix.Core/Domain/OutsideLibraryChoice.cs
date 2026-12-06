using System.Diagnostics.CodeAnalysis;
using Ardalis.SmartEnum;

namespace LamuFlix.Core.Domain;

public sealed class OutsideLibraryChoice : SmartEnum<OutsideLibraryChoice, string>
{
    private const string LikedWireValue = "liked";
    private const string WatchedWireValue = "watched";
    private const string NotInterestedWireValue = "notInterested";
    private const string LikedStoredValue = "liked";
    private const string WatchedStoredValue = "watched";
    private const string NotInterestedStoredValue = "not-interested";

    public static readonly OutsideLibraryChoice Liked = new(LikedWireValue, LikedStoredValue);

    public static readonly OutsideLibraryChoice Watched = new(WatchedWireValue, WatchedStoredValue);

    public static readonly OutsideLibraryChoice NotInterested = new(NotInterestedWireValue, NotInterestedStoredValue);

    private OutsideLibraryChoice(string wireValue, string storedValue) : base(wireValue, storedValue)
    {
    }

    public string WireValue => Name;

    public string StoredValue => Value;

    public static bool TryFromWireValue(
        string? wireValue,
        [NotNullWhen(true)] out OutsideLibraryChoice? choice)
    {
        if (wireValue is null || !TryFromName(wireValue, out var found) || found is null)
        {
            choice = null;
            return false;
        }

        choice = found;
        return true;
    }
}
