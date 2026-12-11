using System.Linq.Expressions;
using Inventario.Proveedores.Domain;

namespace Inventario.Proveedores.Application;

public sealed record ProveedorDto(
    Guid Id,
    string? Codigo,
    string Nombre,
    string? Nit,
    string? ContactoNombre,
    string? Telefono,
    string? Whatsapp,
    string? Email,
    string? Direccion,
    string? Ciudad,
    int DiasCredito,
    string? Notas,
    bool Activo,
    DateTimeOffset CreadoEn)
{
    /// <summary>Proyección para consultas (EF Core la traduce a SQL).</summary>
    internal static readonly Expression<Func<Proveedor, ProveedorDto>> Desde = p => new ProveedorDto(
        p.Id, p.Codigo, p.Nombre, p.Nit, p.ContactoNombre, p.Telefono, p.Whatsapp, p.Email,
        p.Direccion, p.Ciudad, p.DiasCredito, p.Notas, p.Activo, p.CreadoEn);

    private static readonly Func<Proveedor, ProveedorDto> Convertir = Desde.Compile();

    internal static ProveedorDto De(Proveedor p) => Convertir(p);
}
