namespace Inventario.SharedKernel.Application;

/// <summary>Documentos que llevan número legible y consecutivo por empresa y sucursal.</summary>
public static class TiposConsecutivo
{
    public const string Venta = "venta";
    public const string OrdenCompra = "orden_compra";
    public const string Devolucion = "devolucion";
    public const string Abono = "abono";
    public const string Conteo = "conteo";

    public const string Check = "('venta','orden_compra','devolucion','abono','conteo')";
}

/// <summary>
/// RN-17: entrega el siguiente número de un documento (V-000001, V-000002...). Debe llamarse dentro
/// de una transacción (<see cref="IUnidadDeTrabajo"/>): la fila del consecutivo queda bloqueada
/// hasta confirmar, y si la transacción se deshace el número no se pierde, así no quedan saltos.
/// </summary>
public interface IConsecutivos
{
    Task<string> SiguienteAsync(string tipoDocumento, Guid sucursalId, string prefijo, CancellationToken ct);
}
