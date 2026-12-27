using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Inventario.Ventas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

/// <summary>RF-VEN-08: crea un cliente; el documento no se repite en la empresa.</summary>
public sealed class CrearClienteHandler(IVentasDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ClienteDto>> HandleAsync(DatosCliente datos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ClienteDto>(VentasErrores.SinEmpresa);

        var registro = await LecturaClientes.RegistroAsync(db, tenantId, OrigenAutorizacion.Ficha, usuario.UsuarioId, ct);
        Cliente cliente;
        try { cliente = Cliente.Crear(tenantId, datos, registro, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<ClienteDto>(VentasErrores.Datos(ex)); }

        if (await LecturaClientes.DocumentoEnUsoAsync(db, cliente.TipoDocumento, cliente.NumeroDocumento, null, ct))
            return Result.Failure<ClienteDto>(VentasErrores.ClienteDuplicado);

        db.Clientes.Add(cliente);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.EsDuplicado()) { return Result.Failure<ClienteDto>(VentasErrores.ClienteDuplicado); }
        return Result.Success(LecturaClientes.ADto(cliente));
    }
}

public sealed class ActualizarClienteHandler(IVentasDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ClienteDto>> HandleAsync(Guid id, DatosCliente datos, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Result.Failure<ClienteDto>(VentasErrores.ClienteNoEncontrado);

        var registro = await LecturaClientes.RegistroAsync(db, cliente.TenantId, OrigenAutorizacion.Ficha, usuario.UsuarioId, ct);
        try { cliente.Actualizar(datos, registro, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<ClienteDto>(VentasErrores.Datos(ex)); }

        if (await LecturaClientes.DocumentoEnUsoAsync(db, cliente.TipoDocumento, cliente.NumeroDocumento, cliente.Id, ct))
            return Result.Failure<ClienteDto>(VentasErrores.ClienteDuplicado);

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.EsDuplicado()) { return Result.Failure<ClienteDto>(VentasErrores.ClienteDuplicado); }
        return Result.Success(LecturaClientes.ADto(cliente));
    }
}

public sealed class ObtenerClienteHandler(IVentasDbContext db)
{
    public async Task<Result<ClienteDto>> HandleAsync(Guid id, CancellationToken ct)
    {
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        return cliente is null
            ? Result.Failure<ClienteDto>(VentasErrores.ClienteNoEncontrado)
            : Result.Success(LecturaClientes.ADto(cliente));
    }
}

/// <summary>RNF-LEG-01: el historial de autorizaciones del cliente, la más reciente primero (la prueba que puede pedir).</summary>
public sealed class ListarAutorizacionesClienteHandler(IVentasDbContext db)
{
    public async Task<Result<List<AutorizacionClienteDto>>> HandleAsync(Guid clienteId, CancellationToken ct)
    {
        if (!await db.Clientes.AnyAsync(c => c.Id == clienteId, ct))
            return Result.Failure<List<AutorizacionClienteDto>>(VentasErrores.ClienteNoEncontrado);
        return Result.Success(await db.AutorizacionesClientes.Where(a => a.ClienteId == clienteId)
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Id)
            .Select(a => new AutorizacionClienteDto(a.Id, a.Fecha, a.Origen,
                db.Usuarios.Where(u => u.Id == a.UsuarioId).Select(u => u.Nombre).FirstOrDefault(),
                a.Datos, a.Whatsapp, a.Llamada, a.Correo, a.Texto))
            .ToListAsync(ct));
    }
}

/// <summary>El texto que se le muestra al cliente antes de pedirle la autorización, con el nombre del negocio.</summary>
public sealed class TextoAutorizacionHandler(IVentasDbContext db, ITenantContext tenant)
{
    public async Task<Result<TextoAutorizacionDto>> HandleAsync(CancellationToken ct) => tenant.TenantId is { } tenantId
        ? Result.Success(new TextoAutorizacionDto(await LecturaClientes.TextoAsync(db, tenantId, ct)))
        : Result.Failure<TextoAutorizacionDto>(VentasErrores.SinEmpresa);
}

/// <summary>Busca por número de documento (empieza por) o por nombre (contiene), sin importar mayúsculas.</summary>
public sealed class BuscarClientesHandler(IVentasDbContext db)
{
    public async Task<Pagina<ClienteResumenDto>> HandleAsync(string? texto, int? pagina, int? tamano, CancellationToken ct)
    {
        var (numero, tam) = Paginacion.Normalizar(pagina, tamano);
        var clientes = db.Clientes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var nombre = texto.Trim().ToUpperInvariant();
            var documento = nombre.Replace(".", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal);
#pragma warning disable CA1304, CA1311, CA1862 // se traduce a SQL upper()
            clientes = clientes.Where(c => c.NumeroDocumento.StartsWith(documento) || c.Nombre.ToUpper().Contains(nombre));
#pragma warning restore CA1304, CA1311, CA1862
        }

        var total = await clientes.CountAsync(ct);
        var items = await clientes
            .OrderBy(c => c.Nombre).ThenBy(c => c.Id)
            .Skip((numero - 1) * tam).Take(tam)
            .Select(c => new ClienteResumenDto(c.Id, c.TipoDocumento, c.NumeroDocumento, c.Nombre, c.Telefono))
            .ToListAsync(ct);
        return new Pagina<ClienteResumenDto>(items, numero, tam, total);
    }
}

internal static class LecturaClientes
{
    /// <summary>Lo que se guarda como prueba: quién la registra y el texto que muestra la pantalla.</summary>
    public static async Task<RegistroAutorizacion> RegistroAsync(
        IVentasDbContext db, Guid tenantId, OrigenAutorizacion origen, Guid? usuarioId, CancellationToken ct) =>
        new(origen, usuarioId, await TextoAsync(db, tenantId, ct));

    public static async Task<string> TextoAsync(IVentasDbContext db, Guid tenantId, CancellationToken ct) =>
        TextoAutorizacion.Para(await db.Empresas.Where(e => e.Id == tenantId).Select(e => e.NombreComercial).FirstAsync(ct));

    public static Task<bool> DocumentoEnUsoAsync(
        IVentasDbContext db, TipoDocumento tipo, string numero, Guid? excepto, CancellationToken ct) =>
        db.Clientes.AsNoTracking().AnyAsync(
            c => c.TipoDocumento == tipo && c.NumeroDocumento == numero && (excepto == null || c.Id != excepto), ct);

    public static ClienteDto ADto(Cliente c) => new(
        c.Id, c.TipoDocumento, c.NumeroDocumento, c.Nombre, c.Telefono, c.Whatsapp, c.Email, c.Direccion, c.Ciudad,
        c.AutorizaDatos, c.AutorizaWhatsapp, c.AutorizaLlamada, c.AutorizaEmail, c.FechaAutorizacion, c.CreditoHabilitado, c.CreditoHabilitadoEn, c.CupoCredito, c.Notas, c.CreadoEn);
}

/// <summary>
/// RF-CAR-19: el Dueño habilita o deshabilita el crédito de un cliente y fija su cupo (0 = sin tope).
/// Habilitar o deshabilitar exige el permiso de aprobar créditos.
/// </summary>
public sealed class ConfigurarCreditoClienteHandler(IVentasDbContext db, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ClienteDto>> HandleAsync(Guid id, bool? habilitado, decimal? cupo, bool puedeAprobar, CancellationToken ct)
    {
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ClienteDto>(VentasErrores.SinUsuario);
        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Result.Failure<ClienteDto>(VentasErrores.ClienteNoEncontrado);

        var ahora = clock.GetUtcNow();
        if (habilitado is { } h && h != cliente.CreditoHabilitado)
        {
            if (!puedeAprobar) return Result.Failure<ClienteDto>(VentasErrores.SinPermisoHabilitar);
            if (h) cliente.HabilitarCredito(usuarioId, ahora);
            else cliente.DeshabilitarCredito(ahora);
        }

        try { if (cupo is { } valor) cliente.DefinirCupo(valor, ahora); }
        catch (DomainException ex) { return Result.Failure<ClienteDto>(VentasErrores.Datos(ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success(LecturaClientes.ADto(cliente));
    }
}
