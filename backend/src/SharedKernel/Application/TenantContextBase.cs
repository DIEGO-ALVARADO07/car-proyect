namespace Inventario.SharedKernel.Application;

/// <summary>Implementación común del contador de elevaciones de <see cref="ITenantContext"/>.</summary>
public abstract class TenantContextBase : ITenantContext
{
    private int _elevaciones;

    public abstract Guid? TenantId { get; }
    public abstract bool IsSuperAdmin { get; }

    public bool OmitirFiltroEmpresa => IsSuperAdmin || _elevaciones > 0;

    public IDisposable ElevarAccesoSistema()
    {
        _elevaciones++;
        return new Elevacion(this);
    }

    private sealed class Elevacion(TenantContextBase owner) : IDisposable
    {
        private bool _liberada;

        public void Dispose()
        {
            if (_liberada) return;
            _liberada = true;
            owner._elevaciones--;
        }
    }
}
