using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Seguridad;

/// <summary>Permiso del catálogo global (ej. "ventas.registrar"). Los roles agrupan permisos.</summary>
public sealed class Permiso : Entity
{
    public string Codigo { get; private set; } = null!;
    public string Modulo { get; private set; } = null!;
    public string Descripcion { get; private set; } = null!;

    private Permiso() { }

    public static Permiso Crear(Guid id, string codigo, string modulo, string descripcion) =>
        new() { Id = id, Codigo = codigo, Modulo = modulo, Descripcion = descripcion };
}
