using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LamuFlix.Core.Ports;

namespace LamuFlix.Infrastructure.Adapters;

internal sealed class SubtitleRequestPolicyHandler(SubtitleRequestPolicy policy) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RequestUri is not null && !policy.IsPermitted(request.RequestUri))
        {
            throw new SubtitleProviderFailureException(
                $"Subtitle provider {policy.ProviderId} refused a destination outside its configured policy.");
        }

        return base.SendAsync(request, cancellationToken);
    }
}
