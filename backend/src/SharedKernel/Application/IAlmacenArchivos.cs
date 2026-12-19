namespace Inventario.SharedKernel.Application;

/// <summary>
/// Guarda los archivos que suben los usuarios (la factura PDF del proveedor y, más adelante, el
/// soporte de un gasto). La base de datos guarda solo la clave; el acceso se controla por el
/// registro que la tiene (con RLS), nunca por la clave sola.
/// </summary>
public interface IAlmacenArchivos
{
    /// <summary>Clave nueva y única dentro de la carpeta de la empresa.</summary>
    /// <param name="carpeta">Minúsculas, números y guiones (ej. "facturas-proveedor").</param>
    /// <param name="extension">Con punto (ej. ".pdf").</param>
    string NuevaClave(Guid tenantId, string carpeta, string extension);

    Task GuardarAsync(string clave, byte[] contenido, CancellationToken ct);

    /// <summary>null si el archivo ya no existe.</summary>
    Task<byte[]?> LeerAsync(string clave, CancellationToken ct);

    Task EliminarAsync(string clave, CancellationToken ct);
}
