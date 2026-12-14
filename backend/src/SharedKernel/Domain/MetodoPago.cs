namespace Inventario.SharedKernel.Domain;

/// <summary>
/// Cómo se pagó o se entregó un dinero. La aplicación solo lo REGISTRA: no procesa pagos.
/// Lo usan la caja, las ventas, los abonos y los gastos.
/// </summary>
public enum MetodoPago
{
    Efectivo,
    Transferencia,
    Nequi,
    Daviplata,
    Tarjeta,
    Otro,
}

public static class MetodosPago
{
    /// <summary>Restricción CHECK de las columnas metodo_pago (mismo texto que guarda la base).</summary>
    public const string Check = "('efectivo','transferencia','nequi','daviplata','tarjeta','otro')";
}
