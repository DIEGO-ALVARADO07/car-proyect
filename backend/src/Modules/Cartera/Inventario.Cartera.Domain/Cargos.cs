using Inventario.SharedKernel.Domain;

namespace Inventario.Cartera.Domain;

public enum TipoCargo
{
    RecargoMora,
    InteresMora,
    Otro,
}

public enum EstadoCargo
{
    Aplicado,
    Condonado,
}

/// <summary>
/// RF-CAR-25 y 26: cargo sobre una cuota (hoy, el recargo por mora automático). Queda en la cuota y
/// en el saldo; el Dueño puede condonarlo con motivo mientras no se haya pagado.
/// </summary>
public sealed class CargoCredito : Entity, ITenantEntity, IAuditable
{
    public const int MaxMotivo = 200;

    public Guid TenantId { get; private set; }
    public Guid CreditoId { get; private set; }
    public Guid? CuotaId { get; private set; }
    public TipoCargo Tipo { get; private set; }
    public decimal Valor { get; private set; }

    /// <summary>Día al que corresponde (único por cuota y fecha: la tarea no lo repite).</summary>
    public DateOnly Fecha { get; private set; }
    public bool Automatico { get; private set; }
    public EstadoCargo Estado { get; private set; }
    public Guid? UsuarioId { get; private set; }
    public Guid? CondonadoPor { get; private set; }
    public DateTimeOffset? CondonadoEn { get; private set; }
    public string? Motivo { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private CargoCredito() { }

    internal static CargoCredito RecargoMora(Credito credito, CuotaCredito cuota, decimal valor, DateOnly fecha, DateTimeOffset ahora) => new()
    {
        TenantId = credito.TenantId,
        CreditoId = credito.Id,
        CuotaId = cuota.Id,
        Tipo = TipoCargo.RecargoMora,
        Valor = valor,
        Fecha = fecha,
        Automatico = true,
        Estado = EstadoCargo.Aplicado,
        CreadoEn = ahora,
    };

    internal void Condonar(Guid usuarioId, string? motivo, DateTimeOffset ahora)
    {
        if (Estado == EstadoCargo.Condonado) throw new DomainException("El cargo ya fue condonado.");
        Motivo = Texto.Obligatorio(motivo, MaxMotivo, "El motivo de la condonación");
        Estado = EstadoCargo.Condonado;
        CondonadoPor = usuarioId;
        CondonadoEn = ahora;
    }
}
