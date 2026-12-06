using LamuFlix.Core.Domain;

namespace LamuFlix.Core.Features.Recommendations;

public sealed record RecordOutsideLibraryChoiceCommand(int TmdbId, OutsideLibraryChoice Choice);
