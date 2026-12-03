using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;
using JitHub.Core.Services.Authentication;

namespace JitHub.Core.Services.GitHub.Client;

/// <summary>
/// Builds GitHub REST requests: the sign-in header, a JSON body, the API
/// version, line endings in text, and optional query parameters.
/// </summary>
internal static class GitHubApiRequests
{
    /// <summary>The API version that issue comment requests use.</summary>
    public const string CommentApiVersion = "2026-03-10";

    public static HttpRequestMessage CreateAuthenticatedRequest(HttpMethod method, string relativePath, string token)
    {
        HttpRequestMessage request = new(method, relativePath);
        if (!GitHubAuthenticationConstants.IsPublicAccessToken(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return request;
    }

    public static void SetApiVersion(HttpRequestMessage request, string version)
    {
        request.Headers.Remove("X-GitHub-Api-Version");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", version);
    }

    public static HttpRequestMessage CreateJsonRequest<T>(
        HttpMethod method,
        string relativePath,
        string token,
        T payload,
        JsonTypeInfo<T> jsonTypeInfo)
    {
        HttpRequestMessage request = CreateAuthenticatedRequest(method, relativePath, token);
        request.Content = JsonContent.Create(payload, jsonTypeInfo);
        return request;
    }

    public static string? NormalizeLineEndings(string? value)
    {
        return string.IsNullOrEmpty(value)
            ? value
            : value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    public static void AddOptionalQueryParameter(List<string> queryParts, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            queryParts.Add($"{name}={Uri.EscapeDataString(value)}");
        }
    }
}
