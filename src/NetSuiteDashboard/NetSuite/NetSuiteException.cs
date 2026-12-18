using System.Net;

namespace NetSuiteDashboard.NetSuite;

public sealed class NetSuiteException(string message, HttpStatusCode? status = null, string? errorCode = null, string? query = null, Exception? inner = null)
    : Exception(message, inner)
{
    public HttpStatusCode? Status { get; } = status;
    public string? ErrorCode { get; } = errorCode;
    public string? Query { get; } = query;
}
