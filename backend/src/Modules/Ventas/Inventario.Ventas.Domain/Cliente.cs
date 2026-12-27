using System.Text.RegularExpressions;
using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Domain;

public enum TipoDocumento
{
    /// <summary>Cédula de ciudadanía.</summary>
    Cc,
    /// <summary>Cédula de extranjería.</summary>
    Ce,
    Nit,
    /// <summary>Pasaporte.</summary>
    Pas,
    /// <summary>Permiso por protección temporal.</summary>
    Ppt,
    /// <summary>Tarjeta de identidad.</summary>
    Ti,
    Otro,
}

/// <summary>
/// RF-VEN-08: comprador identificado, útil para garantía, para facturar y (más adelante) para el
/// crédito. NO es un usuario: no inicia sesión (RN-23). Su documento es único en la empresa.
/// </summary>
public sealed partial class Cliente : Entity, ITenantEntity, IAuditable
{
    /// <summary>RF-AUD-01: los cambios del cliente (crédito habilitado, cupo, autorizaciones).</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio == CambioAuditado.Modificado;


    public const int MaxNumeroDocumento = 20;
    public const int MaxNombre = 150;
    public const int MaxTelefono = 20;
    public const int MaxEmail = 150;
    public const int MaxDireccion = 200;
    public const int MaxCiudad = 80;
    public const int MaxNotas = 500;

    public Guid TenantId { get; private set; }
    public TipoDocumento TipoDocumento { get; private set; }
    public string NumeroDocumento { get; private set; } = null!;
    public string Nombre { get; private set; } = null!;
    public string? Telefono { get; private set; }
    public string? Whatsapp { get; private set; }
    public string? Email { get; private set; }
    public string? Direccion { get; private set; }
    public string? Ciudad { get; private set; }

    /// <summary>Cupo (0 = sin tope) y habilitación de crédito (RF-CAR-17/19).</summary>
    public decimal CupoCredito { get; private set; }
    public bool CreditoHabilitado { get; private set; }
    public Guid? CreditoHabilitadoPor { get; private set; }
    public DateTimeOffset? CreditoHabilitadoEn { get; private set; }

    /// <summary>Autorización de tratamiento de datos (Ley 1581 de 2012).</summary>
    public bool AutorizaDatos { get; private set; }

    /// <summary>Canales autorizados para gestiones de cobro (Ley 2300 de 2023, art. 2).</summary>
    public bool AutorizaWhatsapp { get; private set; }
    public bool AutorizaLlamada { get; private set; }
    public bool AutorizaEmail { get; private set; }

    /// <summary>Cuándo autorizó el tratamiento vigente; el historial completo está en <see cref="Autorizaciones"/>.</summary>
    public DateTimeOffset? FechaAutorizacion { get; private set; }
    public string? Notas { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    /// <summary>RNF-LEG-01: cada autorización, cambio o retiro, con quién la registró y el texto mostrado.</summary>
    public IReadOnlyCollection<AutorizacionCliente> Autorizaciones => _autorizaciones;
    private readonly List<AutorizacionCliente> _autorizaciones = [];

    private Cliente() { }

    public static Cliente Crear(Guid tenantId, DatosCliente datos, RegistroAutorizacion registro, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty) throw new DomainException("El cliente debe pertenecer a una empresa.");
        var cliente = new Cliente { TenantId = tenantId, CreadoEn = ahora };
        cliente.Aplicar(datos, registro, ahora);
        cliente.ActualizadoEn = null;
        return cliente;
    }

    public void Actualizar(DatosCliente datos, RegistroAutorizacion registro, DateTimeOffset ahora) => Aplicar(datos, registro, ahora);

    /// <summary>
    /// RN-18 / RF-CAR-16 / 19: el Dueño aprueba el primer crédito (o lo habilita desde la ficha); desde
    /// ahí cualquier vendedor le vende a crédito sin pedir permiso.
    /// </summary>
    public void HabilitarCredito(Guid usuarioId, DateTimeOffset ahora)
    {
        if (CreditoHabilitado) return;
        CreditoHabilitado = true;
        CreditoHabilitadoPor = usuarioId;
        CreditoHabilitadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>RF-CAR-31: el cliente respondió "NO" o "BAJA": no recibe más recordatorios por WhatsApp.</summary>
    public void RevocarWhatsapp(DateTimeOffset ahora)
    {
        if (!AutorizaWhatsapp) return;
        AutorizaWhatsapp = false;
        ActualizadoEn = ahora;
        _autorizaciones.Add(AutorizacionCliente.Crear(this,
            new RegistroAutorizacion(OrigenAutorizacion.Whatsapp, null, "El cliente respondió por WhatsApp que no quiere más mensajes."), ahora));
    }

    /// <summary>RF-CAR-19: el siguiente crédito vuelve a necesitar aprobación del Dueño.</summary>
    public void DeshabilitarCredito(DateTimeOffset ahora)
    {
        if (!CreditoHabilitado) return;
        CreditoHabilitado = false;
        CreditoHabilitadoPor = null;
        CreditoHabilitadoEn = null;
        ActualizadoEn = ahora;
    }

    /// <summary>RF-CAR-19: cupo de crédito del cliente (0 = sin tope).</summary>
    public void DefinirCupo(decimal cupo, DateTimeOffset ahora)
    {
        if (cupo < 0) throw new DomainException("El cupo de crédito no puede ser negativo.");
        if (decimal.Round(cupo, 2) != cupo) throw new DomainException("El cupo de crédito admite máximo 2 decimales.");
        CupoCredito = cupo;
        ActualizadoEn = ahora;
    }

    private void Aplicar(DatosCliente datos, RegistroAutorizacion registro, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(registro);
        var antes = Autorizado();
        if (!Enum.IsDefined(datos.TipoDocumento)) throw new DomainException("El tipo de documento no es válido.");

        var email = Texto.Opcional(datos.Email, MaxEmail, "El correo")?.ToLowerInvariant();
        if (email is not null && !email.Contains('@', StringComparison.Ordinal)) throw new DomainException("El correo no es válido.");

        TipoDocumento = datos.TipoDocumento;
        NumeroDocumento = NormalizarDocumento(datos.NumeroDocumento);
        Nombre = Texto.Obligatorio(datos.Nombre, MaxNombre, "El nombre del cliente");
        Telefono = Texto.Opcional(datos.Telefono, MaxTelefono, "El teléfono");
        Whatsapp = Texto.Opcional(datos.Whatsapp, MaxTelefono, "El WhatsApp");
        Email = email;
        Direccion = Texto.Opcional(datos.Direccion, MaxDireccion, "La dirección");
        Ciudad = Texto.Opcional(datos.Ciudad, MaxCiudad, "La ciudad");
        Notas = Texto.Opcional(datos.Notas, MaxNotas, "Las notas");

        // La fecha es la de la autorización vigente: si se retira queda vacía, y el retiro va al historial.
        if (datos.AutorizaDatos && !AutorizaDatos) FechaAutorizacion = ahora;
        if (!datos.AutorizaDatos) FechaAutorizacion = null;
        AutorizaDatos = datos.AutorizaDatos;

        // Un canal necesita la autorización de datos y a dónde escribir o llamar.
        AutorizaWhatsapp = datos.AutorizaDatos && datos.AutorizaWhatsapp && Whatsapp is not null;
        AutorizaLlamada = datos.AutorizaDatos && datos.AutorizaLlamada && Telefono is not null;
        AutorizaEmail = datos.AutorizaDatos && datos.AutorizaEmail && Email is not null;
        ActualizadoEn = ahora;

        if (Autorizado() != antes) _autorizaciones.Add(AutorizacionCliente.Crear(this, registro, ahora));
    }

    /// <summary>Lo autorizado y para qué número o correo: si algo cambia, se guarda en el historial.</summary>
    private (bool Datos, string? Whatsapp, string? Llamada, string? Correo) Autorizado() =>
        (AutorizaDatos, AutorizaWhatsapp ? Whatsapp : null, AutorizaLlamada ? Telefono : null, AutorizaEmail ? Email : null);

    /// <summary>"1.234.567" y " 1234567 " son el mismo documento: sin puntos ni espacios, en mayúsculas.</summary>
    public static string NormalizarDocumento(string? numero)
    {
        var limpio = Separadores().Replace(numero ?? "", "").ToUpperInvariant();
        if (limpio.Length is < 3 or > MaxNumeroDocumento || !DocumentoValido().IsMatch(limpio))
            throw new DomainException(
                $"El número de documento debe tener entre 3 y {MaxNumeroDocumento} letras, números o guiones.");
        return limpio;
    }

    [GeneratedRegex(@"[\s\.]")]
    private static partial Regex Separadores();

    [GeneratedRegex("^[A-Z0-9-]+$")]
    private static partial Regex DocumentoValido();
}

public sealed record DatosCliente(
    TipoDocumento TipoDocumento,
    string NumeroDocumento,
    string Nombre,
    string? Telefono = null,
    string? Whatsapp = null,
    string? Email = null,
    string? Direccion = null,
    string? Ciudad = null,
    bool AutorizaDatos = false,
    bool AutorizaWhatsapp = false,
    string? Notas = null,
    bool AutorizaLlamada = false,
    bool AutorizaEmail = false);
