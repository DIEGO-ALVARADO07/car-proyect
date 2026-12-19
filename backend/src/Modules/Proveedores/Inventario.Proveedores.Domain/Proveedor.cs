using Inventario.SharedKernel.Domain;

namespace Inventario.Proveedores.Domain;

/// <summary>
/// RF-PRV-01: a quién le compra el negocio. El código o alias es opcional (numérico o de texto,
/// por ejemplo 045 o PRV-BOSCH) y único por empresa (RN-02); con él se reconoce al proveedor
/// en la importación desde Excel y en los pedidos.
/// </summary>
public sealed class Proveedor : AggregateRoot, ITenantEntity
{
    public const int MaxCodigo = 30;
    public const int MaxNombre = 150;
    public const int MaxNit = 20;
    public const int MaxContacto = 120;
    public const int MaxTelefono = 20;
    public const int MaxEmail = 150;
    public const int MaxDireccion = 200;
    public const int MaxCiudad = 80;
    public const int MaxNotas = 2000;
    public const int MaxDiasCredito = 365;

    /// <summary>RN-30: si no se indica, el proveedor da 60 días para pagar cada factura.</summary>
    public const int DiasCreditoPorDefecto = 60;

    public Guid TenantId { get; private set; }
    public string? Codigo { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string? Nit { get; private set; }
    public string? ContactoNombre { get; private set; }
    public string? Telefono { get; private set; }
    public string? Whatsapp { get; private set; }
    public string? Email { get; private set; }
    public string? Direccion { get; private set; }
    public string? Ciudad { get; private set; }
    public int DiasCredito { get; private set; }
    public string? Notas { get; private set; }
    public bool Activo { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    private Proveedor() { }

    public static Proveedor Crear(Guid tenantId, DatosProveedor datos, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty) throw new DomainException("El proveedor debe pertenecer a una empresa.");

        var proveedor = new Proveedor { TenantId = tenantId, Activo = true, CreadoEn = ahora };
        proveedor.Actualizar(datos);
        return proveedor;
    }

    public void Actualizar(DatosProveedor datos)
    {
        ArgumentNullException.ThrowIfNull(datos);

        if (datos.DiasCredito is < 0 or > MaxDiasCredito)
            throw new DomainException($"Los días de crédito deben estar entre 0 y {MaxDiasCredito}.");

        Nombre = Texto.Obligatorio(datos.Nombre, MaxNombre, "El nombre del proveedor");
        Codigo = NormalizarCodigo(datos.Codigo);
        Nit = Texto.Opcional(datos.Nit, MaxNit, "El NIT");
        ContactoNombre = Texto.Opcional(datos.ContactoNombre, MaxContacto, "El nombre del contacto");
        Telefono = Texto.Opcional(datos.Telefono, MaxTelefono, "El teléfono");
        Whatsapp = Texto.Opcional(datos.Whatsapp, MaxTelefono, "El WhatsApp");
        Email = NormalizarEmail(datos.Email);
        Direccion = Texto.Opcional(datos.Direccion, MaxDireccion, "La dirección");
        Ciudad = Texto.Opcional(datos.Ciudad, MaxCiudad, "La ciudad");
        DiasCredito = datos.DiasCredito;
        Notas = Texto.Opcional(datos.Notas, MaxNotas, "Las notas");
    }

    /// <summary>Un proveedor inactivo no se ofrece para productos ni pedidos nuevos, pero conserva su historia.</summary>
    public void Inactivar() => Activo = false;

    public void Activar() => Activo = true;

    /// <summary>
    /// El código se guarda sin espacios a los lados y en mayúsculas, para que "prv-bosch" y
    /// "PRV-BOSCH" sean el mismo alias (en el Excel y en la búsqueda). Vacío = sin código.
    /// </summary>
    public static string? NormalizarCodigo(string? codigo) => Texto.Codigo(codigo, MaxCodigo, "El código");

    private static string? NormalizarEmail(string? email)
    {
        var limpio = Texto.Opcional(email, MaxEmail, "El correo");
        if (limpio is null) return null;
        if (!limpio.Contains('@', StringComparison.Ordinal) || limpio.Contains(' ', StringComparison.Ordinal))
            throw new DomainException("El correo del proveedor no es válido.");
        return limpio.ToLowerInvariant();
    }
}
