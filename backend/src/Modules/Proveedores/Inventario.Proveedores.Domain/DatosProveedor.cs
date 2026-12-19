namespace Inventario.Proveedores.Domain;

/// <summary>Datos editables de un proveedor (los mismos al crear y al editar).</summary>
public sealed record DatosProveedor(
    string Nombre,
    string? Codigo = null,
    string? Nit = null,
    string? ContactoNombre = null,
    string? Telefono = null,
    string? Whatsapp = null,
    string? Email = null,
    string? Direccion = null,
    string? Ciudad = null,
    int DiasCredito = Proveedor.DiasCreditoPorDefecto,
    string? Notas = null);
