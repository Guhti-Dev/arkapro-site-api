namespace ArkaPro.Site.Domain.Exceptions;

/// <summary>O arkapro-manager-api está fora e não há cópia guardada (vira 503 na API).</summary>
public class ServiceUnavailableException : Exception
{
    public ServiceUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}
