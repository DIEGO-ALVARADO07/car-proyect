using Inventario.SharedKernel.Domain;

namespace Inventario.Ventas.Domain;

/// <summary>Por dónde quedó registrada la autorización o su retiro.</summary>
public enum OrigenAutorizacion
{
    /// <summary>Formulario del cliente.</summary>
    Ficha,
    /// <summary>Datos del cliente diligenciados en una venta.</summary>
    Venta,
    /// <summary>El cliente respondió por WhatsApp que no quiere más mensajes.</summary>
    Whatsapp,
    /// <summary>Ya estaba dada cuando se empezó a guardar el historial.</summary>
    Anterior,
}

/// <summary>Quién registra la autorización, por dónde y el texto que se le mostró.</summary>
public sealed record RegistroAutorizacion(OrigenAutorizacion Origen, Guid? UsuarioId, string Texto);

/// <summary>
/// RNF-LEG-01: la prueba de la autorización (Ley 1581 de 2012, art. 17 b). Una fila cada vez que el
/// cliente autoriza, cambia un canal o se retira; la base no deja editarlas ni borrarlas. Guarda el
/// número o correo autorizado: si cambia, la autorización anterior era para otro.
/// </summary>
public sealed class AutorizacionCliente : Entity, ITenantEntity
{
    public const int MaxTexto = 600;

    public Guid TenantId { get; private set; }
    public Guid ClienteId { get; private set; }
    public DateTimeOffset Fecha { get; private set; }
    public OrigenAutorizacion Origen { get; private set; }

    /// <summary>null si no la registró una persona (respuesta por WhatsApp).</summary>
    public Guid? UsuarioId { get; private set; }

    /// <summary>Tratamiento de datos: false = no autorizado o retirado.</summary>
    public bool Datos { get; private set; }

    /// <summary>Números y correo autorizados para el cobro; null = canal no autorizado.</summary>
    public string? Whatsapp { get; private set; }
    public string? Llamada { get; private set; }
    public string? Correo { get; private set; }

    /// <summary>Texto que se le mostró al cliente, o por qué cambió.</summary>
    public string Texto { get; private set; } = null!;

    private AutorizacionCliente() { }

    internal static AutorizacionCliente Crear(Cliente cliente, RegistroAutorizacion registro, DateTimeOffset ahora) => new()
    {
        TenantId = cliente.TenantId,
        ClienteId = cliente.Id,
        Fecha = ahora,
        Origen = registro.Origen,
        UsuarioId = registro.UsuarioId,
        Datos = cliente.AutorizaDatos,
        Whatsapp = cliente.AutorizaWhatsapp ? cliente.Whatsapp : null,
        Llamada = cliente.AutorizaLlamada ? cliente.Telefono : null,
        Correo = cliente.AutorizaEmail ? cliente.Email : null,
        // Al retirarla no se le mostró ningún texto para aceptar.
        Texto = cliente.AutorizaDatos
            ? SharedKernel.Domain.Texto.Obligatorio(registro.Texto, MaxTexto, "El texto de la autorización")
            : "El cliente retiró la autorización para usar sus datos.",
    };
}

/// <summary>
/// Texto que se le lee o muestra al cliente antes de guardar sus datos (Ley 1581, art. 12). Queda copiado
/// en cada autorización: si cambia, las anteriores conservan el que se mostró ese día.
/// </summary>
public static class TextoAutorizacion
{
    public static string Para(string negocio) =>
        $"Autorizo a {negocio} a guardar y usar mis datos para registrar mis compras, atender garantías, cambios y devoluciones "
        + "y, si compro a crédito, llevar mis pagos y recordármelos por los canales que elija. Puedo conocerlos, corregirlos, "
        + "pedir que los borren o retirar esta autorización cuando quiera.";
}
