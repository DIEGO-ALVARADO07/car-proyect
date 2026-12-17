using Inventario.SharedKernel.Domain;

namespace Inventario.Plataforma.Domain.Seguridad;

/// <summary>
/// Persona que inicia sesión. TenantId null solo para el Super Admin de la plataforma.
/// (Los clientes de los negocios NO son usuarios: no inician sesión.)
/// </summary>
public sealed class Usuario : AggregateRoot, ITenantOptionalEntity, IAuditable
{
    /// <summary>Lo que cambia solo con iniciar sesión (último acceso, intentos) no va a la bitácora.</summary>
    private static readonly string[] CambiosDeSesion =
        [nameof(UltimoAcceso), nameof(IntentosFallidos), nameof(BloqueadoHasta), nameof(ActualizadoEn)];

    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio != CambioAuditado.Modificado || propiedadesModificadas.Any(p => !CambiosDeSesion.Contains(p));


    /// <summary>RF-PLT-09: tras 5 intentos fallidos la cuenta se bloquea temporalmente.</summary>
    public const int MaxIntentosFallidos = 5;
    public static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(15);

    private readonly List<UsuarioRol> _roles = [];
    private readonly List<UsuarioSucursal> _sucursales = [];

    public Guid? TenantId { get; private set; }
    public string Nombre { get; private set; } = null!;
    public string Email { get; private set; } = null!;
    public string? Telefono { get; private set; }
    public string? PasswordHash { get; private set; }
    public bool EsSuperAdmin { get; private set; }
    public decimal DescuentoMaximoPct { get; private set; }
    public EstadoUsuario Estado { get; private set; }
    public int IntentosFallidos { get; private set; }
    public DateTimeOffset? BloqueadoHasta { get; private set; }
    public DateTimeOffset? UltimoAcceso { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ActualizadoEn { get; private set; }

    public IReadOnlyCollection<UsuarioRol> Roles => _roles.AsReadOnly();

    /// <summary>RF-PLT-05: sucursales donde puede trabajar. Vacío = todas las de la empresa.</summary>
    public IReadOnlyCollection<UsuarioSucursal> Sucursales => _sucursales.AsReadOnly();

    private Usuario() { }

    public static Usuario CrearSuperAdmin(string nombre, string email, string passwordHash, DateTimeOffset ahora)
    {
        var usuario = Nuevo(null, nombre, email, passwordHash, ahora);
        usuario.EsSuperAdmin = true;
        return usuario;
    }

    public static Usuario CrearDeEmpresa(
        Guid tenantId, string nombre, string email, string passwordHash, Guid rolId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty) throw new DomainException("El usuario debe pertenecer a una empresa.");
        var usuario = Nuevo(tenantId, nombre, email, passwordHash, ahora);
        usuario.AsignarRol(rolId);
        return usuario;
    }

    /// <summary>
    /// RF-PLT-05 y 17: usuario creado por el Dueño. Queda invitado (sin contraseña) hasta que abra el
    /// enlace de un solo uso y la cree.
    /// </summary>
    public static Usuario CrearInvitado(Guid tenantId, string nombre, string email, string? telefono, Guid rolId, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty) throw new DomainException("El usuario debe pertenecer a una empresa.");
        var usuario = Nuevo(tenantId, nombre, email, null, ahora);
        usuario.Telefono = Texto.Opcional(telefono, MaxTelefono, "El teléfono");
        usuario.AsignarRol(rolId);
        return usuario;
    }

    public const int MaxNombre = 120;
    public const int MaxTelefono = 20;

    private static Usuario Nuevo(Guid? tenantId, string nombre, string email, string? passwordHash, DateTimeOffset ahora)
    {
        if (string.IsNullOrWhiteSpace(nombre)) throw new DomainException("El nombre del usuario es obligatorio.");
        if (passwordHash is not null && string.IsNullOrWhiteSpace(passwordHash)) throw new DomainException("Falta la contraseña del usuario.");

        return new Usuario
        {
            TenantId = tenantId,
            Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre del usuario"),
            Email = NormalizarEmail(email),
            PasswordHash = passwordHash,
            Estado = passwordHash is null ? EstadoUsuario.Invitado : EstadoUsuario.Activo,
            CreadoEn = ahora,
        };
    }

    public void ActualizarDatos(string nombre, string? telefono, DateTimeOffset ahora)
    {
        Nombre = Texto.Obligatorio(nombre, MaxNombre, "El nombre del usuario");
        Telefono = Texto.Opcional(telefono, MaxTelefono, "El teléfono");
        ActualizadoEn = ahora;
    }

    /// <summary>Un solo rol por usuario: reemplaza el que tenía.</summary>
    public void CambiarRol(Guid rolId, DateTimeOffset ahora)
    {
        if (rolId == Guid.Empty) throw new DomainException("El rol no es válido.");
        if (_roles.Count == 1 && _roles[0].RolId == rolId) return;
        _roles.Clear();
        _roles.Add(new UsuarioRol(rolId));
        ActualizadoEn = ahora;
    }

    public bool TieneRol(Guid rolId) => _roles.Exists(r => r.RolId == rolId);

    /// <summary>Vacío = puede trabajar en todas las sucursales.</summary>
    public void AsignarSucursales(IEnumerable<Guid> sucursales, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        var nuevas = sucursales.Distinct().ToList();
        if (nuevas.Contains(Guid.Empty)) throw new DomainException("La sucursal no es válida.");
        if (nuevas.Count == _sucursales.Count && nuevas.All(id => _sucursales.Exists(s => s.SucursalId == id))) return;
        _sucursales.Clear();
        _sucursales.AddRange(nuevas.Select(id => new UsuarioSucursal(id)));
        ActualizadoEn = ahora;
    }

    /// <summary>RF-PLT-05: el Dueño le quita el acceso (no inicia sesión ni renueva la sesión).</summary>
    public void Bloquear(DateTimeOffset ahora)
    {
        if (EsSuperAdmin) throw new DomainException("El Super Admin no se bloquea desde una empresa.");
        if (Estado == EstadoUsuario.Bloqueado) return;
        Estado = EstadoUsuario.Bloqueado;
        ActualizadoEn = ahora;
    }

    /// <summary>Vuelve a activo; si nunca creó su contraseña, a invitado.</summary>
    public void Desbloquear(DateTimeOffset ahora)
    {
        if (Estado != EstadoUsuario.Bloqueado) return;
        Estado = PasswordHash is null ? EstadoUsuario.Invitado : EstadoUsuario.Activo;
        IntentosFallidos = 0;
        BloqueadoHasta = null;
        ActualizadoEn = ahora;
    }

    /// <summary>RF-PLT-17: el invitado crea su contraseña con el enlace.</summary>
    public void Activar(string passwordHash, DateTimeOffset ahora)
    {
        if (Estado != EstadoUsuario.Invitado) throw new DomainException("La cuenta ya fue activada.");
        CambiarPasswordHash(passwordHash, ahora);
        Estado = EstadoUsuario.Activo;
    }

    /// <summary>RF-PLT-08: contraseña nueva con el enlace de recuperación; también levanta el bloqueo por intentos.</summary>
    public void RestablecerPassword(string passwordHash, DateTimeOffset ahora)
    {
        if (Estado != EstadoUsuario.Activo) throw new DomainException("La cuenta no está activa.");
        CambiarPasswordHash(passwordHash, ahora);
        IntentosFallidos = 0;
        BloqueadoHasta = null;
    }

    public static string NormalizarEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal))
            throw new DomainException("El correo no es válido.");
        return email.Trim().ToLowerInvariant();
    }

    public bool EstaBloqueadoTemporalmente(DateTimeOffset ahora) => BloqueadoHasta is { } hasta && hasta > ahora;

    public bool PuedeIniciarSesion(DateTimeOffset ahora) =>
        Estado == EstadoUsuario.Activo && PasswordHash is not null && !EstaBloqueadoTemporalmente(ahora);

    public void RegistrarAccesoFallido(DateTimeOffset ahora)
    {
        IntentosFallidos++;
        if (IntentosFallidos >= MaxIntentosFallidos)
        {
            BloqueadoHasta = ahora.Add(DuracionBloqueo);
            IntentosFallidos = 0;
        }
        ActualizadoEn = ahora;
    }

    public void RegistrarAccesoExitoso(DateTimeOffset ahora)
    {
        IntentosFallidos = 0;
        BloqueadoHasta = null;
        UltimoAcceso = ahora;
    }

    public void CambiarPasswordHash(string passwordHash, DateTimeOffset ahora)
    {
        if (string.IsNullOrWhiteSpace(passwordHash)) throw new DomainException("Falta la contraseña del usuario.");
        PasswordHash = passwordHash;
        ActualizadoEn = ahora;
    }

    /// <summary>RF-VEN-03: tope de descuento (0 a 100 %) que el vendedor puede dar en una venta.</summary>
    public void DefinirDescuentoMaximo(decimal porcentaje, DateTimeOffset ahora)
    {
        if (porcentaje is < 0 or > 100) throw new DomainException("El descuento máximo debe estar entre 0 % y 100 %.");
        if (decimal.Round(porcentaje, 2) != porcentaje) throw new DomainException("El descuento máximo admite máximo 2 decimales.");
        DescuentoMaximoPct = porcentaje;
        ActualizadoEn = ahora;
    }

    public void AsignarRol(Guid rolId)
    {
        if (rolId == Guid.Empty) throw new DomainException("El rol no es válido.");
        if (_roles.Exists(r => r.RolId == rolId)) return;
        _roles.Add(new UsuarioRol(rolId));
    }
}

/// <summary>Rol asignado a un usuario (tabla usuario_roles).</summary>
public sealed class UsuarioRol : IAuditable
{
    public Guid RolId { get; private set; }

    private UsuarioRol() { }

    public UsuarioRol(Guid rolId) => RolId = rolId;
}

/// <summary>Sucursal donde puede trabajar un usuario (tabla usuario_sucursales).</summary>
public sealed class UsuarioSucursal : IAuditable
{
    public Guid SucursalId { get; private set; }

    private UsuarioSucursal() { }

    public UsuarioSucursal(Guid sucursalId) => SucursalId = sucursalId;
}
