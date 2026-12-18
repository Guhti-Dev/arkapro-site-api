namespace ArkaPro.Site.Domain.Exceptions;

/// <summary>Registro não encontrado (vira 404 na API).</summary>
public class NotFoundException : Exception
{
    public NotFoundException(string message) : base(message) { }
}
