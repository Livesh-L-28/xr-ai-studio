namespace XRAI.Toolkit.Runtime.Providers
{
    /// <summary>
    /// Abstraction for supplying runtime authentication tokens without hardcoding secrets in assets or code.
    /// </summary>
    public interface ICredentialProvider
    {
        string GetBearerToken();
    }
}
