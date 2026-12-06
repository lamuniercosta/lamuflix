using LamuFlix.Core.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LamuFlix.Infrastructure.Persistence.Converters;

public sealed class OutsideLibraryChoiceConverter() : ValueConverter<OutsideLibraryChoice, string>(
    choice => choice.StoredValue,
    storedValue => OutsideLibraryChoice.FromValue(storedValue));
