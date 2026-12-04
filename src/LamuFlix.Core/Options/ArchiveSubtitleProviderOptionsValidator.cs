using System;
using System.Collections.Generic;
using Microsoft.Extensions.Options;

namespace LamuFlix.Core.Options;

public sealed class ArchiveSubtitleProviderOptionsValidator : IValidateOptions<ArchiveSubtitleProviderOptions>
{
    public ValidateOptionsResult Validate(string? name, ArchiveSubtitleProviderOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.Enabled || string.IsNullOrWhiteSpace(options.ApiKey))
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        AddEndpointFailures(options, failures);
        AddHostFailures(options, failures);
        AddBoundFailures(options, failures);
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void AddEndpointFailures(ArchiveSubtitleProviderOptions options, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(options.BaseUrl)
            || !Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri)
            || !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            failures.Add($"{Field(nameof(ArchiveSubtitleProviderOptions.BaseUrl))} must be an absolute https URL.");
        }
    }

    private static void AddHostFailures(ArchiveSubtitleProviderOptions options, List<string> failures)
    {
        AddHosts(options.SearchAllowedHosts, nameof(ArchiveSubtitleProviderOptions.SearchAllowedHosts), failures);
        AddHosts(options.DownloadAllowedHosts, nameof(ArchiveSubtitleProviderOptions.DownloadAllowedHosts), failures);

        if (Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUrl))
        {
            if (!SubtitleHostMatcher.IsListed(baseUrl.IdnHost, options.SearchAllowedHosts))
            {
                failures.Add(
                    $"{Field(nameof(ArchiveSubtitleProviderOptions.BaseUrl))} host must be listed in "
                    + $"{Field(nameof(ArchiveSubtitleProviderOptions.SearchAllowedHosts))}.");
            }

            if (!SubtitleHostMatcher.IsListed(baseUrl.IdnHost, options.DownloadAllowedHosts))
            {
                failures.Add(
                    $"{Field(nameof(ArchiveSubtitleProviderOptions.BaseUrl))} host must be listed in "
                    + $"{Field(nameof(ArchiveSubtitleProviderOptions.DownloadAllowedHosts))}.");
            }
        }
    }

    private static void AddHosts(string[] hosts, string field, List<string> failures)
    {
        if (hosts.Length == 0)
        {
            failures.Add($"{Field(field)} must list at least one host.");
            return;
        }

        for (var index = 0; index < hosts.Length; index++)
        {
            if (!SubtitleHostMatcher.IsBareHost(hosts[index]))
            {
                failures.Add($"{Field(field)}[{index}] must be a bare host name.");
            }
        }
    }

    private static void AddBoundFailures(ArchiveSubtitleProviderOptions options, List<string> failures)
    {
        if (options.MaxCompressedArchiveBytes <= 0)
        {
            failures.Add($"{Field(nameof(ArchiveSubtitleProviderOptions.MaxCompressedArchiveBytes))} must be greater than zero.");
        }

        if (options.MaxExpandedArchiveBytes <= 0)
        {
            failures.Add($"{Field(nameof(ArchiveSubtitleProviderOptions.MaxExpandedArchiveBytes))} must be greater than zero.");
        }

        if (options.MaxArchiveEntries <= 0)
        {
            failures.Add($"{Field(nameof(ArchiveSubtitleProviderOptions.MaxArchiveEntries))} must be greater than zero.");
        }

        if (options.RequestTimeout <= TimeSpan.Zero)
        {
            failures.Add($"{Field(nameof(ArchiveSubtitleProviderOptions.RequestTimeout))} must be greater than zero.");
        }
    }

    private static string Field(string name) => $"{ArchiveSubtitleProviderOptions.SectionName}:{name}";
}
