namespace Inventario.SharedKernel.Domain;

/// <summary>Se lanza cuando una operación violaría una regla de negocio (invariante del dominio).</summary>
public sealed class DomainException : Exception
{
    public DomainException(string message) : base(message) { }

    public DomainException(string message, Exception innerException) : base(message, innerException) { }

    public DomainException() { }
}
