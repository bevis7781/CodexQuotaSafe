namespace CodexQuotaSafe.Core;

internal sealed class CodexRpcException : InvalidOperationException
{
    public CodexRpcException(string method, string message)
        : base(message)
    {
        Method = method;
    }

    public string Method { get; }
}
