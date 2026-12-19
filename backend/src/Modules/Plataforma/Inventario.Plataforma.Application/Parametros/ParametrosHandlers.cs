using Inventario.Plataforma.Application.Abstractions;
using Inventario.Plataforma.Domain.Parametros;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Plataforma.Application.Parametros;

public sealed record ConfiguracionEmpresaDto(bool PermitirStockNegativo, DateTimeOffset? ActualizadoEn);

public sealed record ConfiguracionEmpresaCommand(bool PermitirStockNegativo);

public sealed record ValorUvtDto(int Anio, decimal Valor, decimal TopeFacturaElectronica);

public sealed record FestivoDto(DateOnly Fecha, string Nombre);

/// <param name="Cargados">false = el Super Admin no los ha cargado: se usan los calculados por la Ley Emiliani.</param>
public sealed record FestivosAnioDto(int Anio, bool Cargados, List<FestivoDto> Festivos);

public sealed record DescuentoMaximoDto(Guid UsuarioId, string Nombre, decimal DescuentoMaximoPct);

/// <param name="TasaMensualEquivalentePct">La tasa mensual que da esa tasa efectiva anual (referencia para el Dueño).</param>
public sealed record TasaUsuraDto(
    DateOnly VigenciaDesde, DateOnly VigenciaHasta, decimal TasaEfectivaAnualPct, decimal TasaMensualEquivalentePct,
    string? Fuente, DateTimeOffset ActualizadoEn);

public sealed record TasaUsuraCommand(DateOnly VigenciaHasta, decimal TasaEfectivaAnualPct, string? Fuente);

internal static class ParametrosErrores
{
    public static readonly AppError SinEmpresa =
        AppError.Forbidden("empresa.sin_empresa", "Esta operación la hace un usuario de una empresa.");

    public static readonly AppError SinUsuario =
        AppError.Unauthorized("empresa.sin_usuario", "No se pudo identificar al usuario de la sesión.");

    public static readonly AppError UsuarioNoEncontrado =
        AppError.NotFound("usuario.no_encontrado", "El usuario no existe en la empresa.");

    public static readonly AppError UsuraSolapada =
        AppError.Conflict("usura.solapada", "Ya hay una tasa de usura cargada para parte de ese periodo.");

    public static AppError Datos(string codigo, DomainException ex) => AppError.Validation(codigo, ex.Message);
}

/// <summary>Reglas del negocio de la empresa del usuario (valores por defecto si nunca se configuró).</summary>
public sealed class ObtenerConfiguracionEmpresaHandler(IPlataformaDbContext db, ITenantContext tenant)
{
    public async Task<Result<ConfiguracionEmpresaDto>> HandleAsync(CancellationToken ct)
    {
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ConfiguracionEmpresaDto>(ParametrosErrores.SinEmpresa);
        var configuracion = await db.ConfiguracionesEmpresa.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId, ct);
        return Result.Success(configuracion is null
            ? new ConfiguracionEmpresaDto(false, null)
            : new ConfiguracionEmpresaDto(configuracion.PermitirStockNegativo, configuracion.ActualizadoEn));
    }
}

/// <summary>El Dueño cambia las reglas del negocio (RF-INV-09: permitir vender sin stock).</summary>
public sealed class CambiarConfiguracionEmpresaHandler(
    IPlataformaDbContext db, ITenantContext tenant, IUsuarioActual usuario, TimeProvider clock)
{
    public async Task<Result<ConfiguracionEmpresaDto>> HandleAsync(ConfiguracionEmpresaCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (tenant.TenantId is not { } tenantId) return Result.Failure<ConfiguracionEmpresaDto>(ParametrosErrores.SinEmpresa);
        if (usuario.UsuarioId is not { } usuarioId) return Result.Failure<ConfiguracionEmpresaDto>(ParametrosErrores.SinUsuario);

        var configuracion = await db.ConfiguracionesEmpresa.FirstOrDefaultAsync(c => c.TenantId == tenantId, ct);
        if (configuracion is null)
        {
            configuracion = ConfiguracionEmpresa.PorDefecto(tenantId);
            db.ConfiguracionesEmpresa.Add(configuracion);
        }

        configuracion.Cambiar(command.PermitirStockNegativo, usuarioId, clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Result.Success(new ConfiguracionEmpresaDto(configuracion.PermitirStockNegativo, configuracion.ActualizadoEn));
    }
}

/// <summary>RF-VEN-17: valores de la UVT por año (los carga el Super Admin).</summary>
public sealed class ListarValoresUvtHandler(IPlataformaDbContext db)
{
    public Task<List<ValorUvtDto>> HandleAsync(CancellationToken ct) =>
        db.ValoresUvt.AsNoTracking()
            .OrderByDescending(u => u.Anio)
            .Select(u => new ValorUvtDto(u.Anio, u.Valor, u.Valor * Facturacion.UvtFacturaElectronica))
            .ToListAsync(ct);
}

/// <summary>El Super Admin registra o corrige la UVT de un año.</summary>
public sealed class GuardarValorUvtHandler(IPlataformaDbContext db, TimeProvider clock)
{
    public async Task<Result<ValorUvtDto>> HandleAsync(int anio, decimal valor, CancellationToken ct)
    {
        try
        {
            var uvt = await db.ValoresUvt.FirstOrDefaultAsync(u => u.Anio == anio, ct);
            if (uvt is null) db.ValoresUvt.Add(uvt = ValorUvt.Crear(anio, valor, clock.GetUtcNow()));
            else uvt.Actualizar(valor, clock.GetUtcNow());

            await db.SaveChangesAsync(ct);
            return Result.Success(new ValorUvtDto(uvt.Anio, uvt.Valor, uvt.Valor * Facturacion.UvtFacturaElectronica));
        }
        catch (DomainException ex)
        {
            return Result.Failure<ValorUvtDto>(ParametrosErrores.Datos("uvt.datos", ex));
        }
    }
}

/// <summary>RF-PLT-16: festivos de Colombia de un año (los cargados o, si no hay, los calculados).</summary>
public sealed class ListarFestivosHandler(IPlataformaDbContext db)
{
    public async Task<Result<FestivosAnioDto>> HandleAsync(int anio, CancellationToken ct)
    {
        if (anio is < 1984 or > 2200) return Result.Failure<FestivosAnioDto>(AppError.Validation("festivos.anio", "El año no es válido."));
        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, 12, 31);
        var cargados = await db.Festivos.AsNoTracking()
            .Where(f => f.Pais == FestivosColombia.Pais && f.Fecha >= desde && f.Fecha <= hasta)
            .OrderBy(f => f.Fecha).Select(f => new FestivoDto(f.Fecha, f.Nombre)).ToListAsync(ct);
        return cargados.Count > 0
            ? Result.Success(new FestivosAnioDto(anio, true, cargados))
            : Result.Success(new FestivosAnioDto(anio, false, [.. FestivosColombia.Del(anio).Select(f => new FestivoDto(f.Fecha, f.Nombre))]));
    }
}

/// <summary>
/// RF-PLT-16: el Super Admin carga (o corrige) los festivos de un año; reemplaza los que había. Sin
/// lista, se guardan los calculados por la Ley Emiliani.
/// </summary>
public sealed class GuardarFestivosHandler(IPlataformaDbContext db)
{
    public async Task<Result<FestivosAnioDto>> HandleAsync(int anio, IReadOnlyList<FestivoDto>? festivos, CancellationToken ct)
    {
        if (anio is < 1984 or > 2200) return Result.Failure<FestivosAnioDto>(AppError.Validation("festivos.anio", "El año no es válido."));
        var lista = festivos is { Count: > 0 } ? festivos : [.. FestivosColombia.Del(anio).Select(f => new FestivoDto(f.Fecha, f.Nombre))];
        if (lista.Any(f => f.Fecha.Year != anio))
            return Result.Failure<FestivosAnioDto>(AppError.Validation("festivos.fecha", $"Todas las fechas deben ser de {anio}."));
        if (lista.GroupBy(f => f.Fecha).Any(g => g.Count() > 1))
            return Result.Failure<FestivosAnioDto>(AppError.Validation("festivos.fecha", "Hay fechas repetidas."));

        List<Festivo> nuevos;
        try { nuevos = [.. lista.Select(f => Festivo.Crear(f.Fecha, f.Nombre))]; }
        catch (DomainException ex) { return Result.Failure<FestivosAnioDto>(ParametrosErrores.Datos("festivos.datos", ex)); }

        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, 12, 31);
        db.Festivos.RemoveRange(await db.Festivos
            .Where(f => f.Pais == FestivosColombia.Pais && f.Fecha >= desde && f.Fecha <= hasta).ToListAsync(ct));
        db.Festivos.AddRange(nuevos);
        await db.SaveChangesAsync(ct);
        return Result.Success(new FestivosAnioDto(anio, true, [.. nuevos.OrderBy(f => f.Fecha).Select(f => new FestivoDto(f.Fecha, f.Nombre))]));
    }
}

/// <summary>RF-VEN-03: el Dueño fija el porcentaje máximo de descuento de un usuario de su empresa.</summary>
public sealed class DefinirDescuentoMaximoHandler(IPlataformaDbContext db, ITenantContext tenant, TimeProvider clock)
{
    public async Task<Result<DescuentoMaximoDto>> HandleAsync(Guid usuarioId, decimal porcentaje, CancellationToken ct)
    {
        if (tenant.TenantId is null) return Result.Failure<DescuentoMaximoDto>(ParametrosErrores.SinEmpresa);

        // El filtro por empresa deja fuera a usuarios de otras empresas (y al Super Admin).
        var usuario = await db.Usuarios.FirstOrDefaultAsync(u => u.Id == usuarioId, ct);
        if (usuario is null) return Result.Failure<DescuentoMaximoDto>(ParametrosErrores.UsuarioNoEncontrado);

        try { usuario.DefinirDescuentoMaximo(porcentaje, clock.GetUtcNow()); }
        catch (DomainException ex) { return Result.Failure<DescuentoMaximoDto>(ParametrosErrores.Datos("usuario.descuento", ex)); }

        await db.SaveChangesAsync(ct);
        return Result.Success(new DescuentoMaximoDto(usuario.Id, usuario.Nombre, usuario.DescuentoMaximoPct));
    }
}

/// <summary>RF-CAR-22: tasas de usura cargadas, la más reciente primero.</summary>
public sealed class ListarTasasUsuraHandler(IPlataformaDbContext db)
{
    public async Task<List<TasaUsuraDto>> HandleAsync(CancellationToken ct)
    {
        var tasas = await db.TasasUsura.AsNoTracking()
            .Where(t => t.Modalidad == TasaUsura.ConsumoOrdinario)
            .OrderByDescending(t => t.VigenciaDesde)
            .ToListAsync(ct);
        return [.. tasas.Select(LecturaUsura.Dto)];
    }
}

/// <summary>
/// El Super Admin registra (o corrige) la tasa de usura de un periodo, identificado por su fecha
/// de inicio. Los periodos no se pueden cruzar: en cada día rige una sola tasa.
/// </summary>
public sealed class GuardarTasaUsuraHandler(IPlataformaDbContext db, TimeProvider clock)
{
    public async Task<Result<TasaUsuraDto>> HandleAsync(DateOnly desde, TasaUsuraCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        var solapada = await db.TasasUsura.AnyAsync(t =>
            t.Modalidad == TasaUsura.ConsumoOrdinario && t.VigenciaDesde != desde
            && t.VigenciaDesde <= command.VigenciaHasta && t.VigenciaHasta >= desde, ct);
        if (solapada) return Result.Failure<TasaUsuraDto>(ParametrosErrores.UsuraSolapada);

        try
        {
            var tasa = await db.TasasUsura.FirstOrDefaultAsync(t => t.Modalidad == TasaUsura.ConsumoOrdinario && t.VigenciaDesde == desde, ct);
            if (tasa is null)
                db.TasasUsura.Add(tasa = TasaUsura.Crear(desde, command.VigenciaHasta, command.TasaEfectivaAnualPct, command.Fuente, clock.GetUtcNow()));
            else
                tasa.Actualizar(command.VigenciaHasta, command.TasaEfectivaAnualPct, command.Fuente, clock.GetUtcNow());

            await db.SaveChangesAsync(ct);
            return Result.Success(LecturaUsura.Dto(tasa));
        }
        catch (DomainException ex)
        {
            return Result.Failure<TasaUsuraDto>(ParametrosErrores.Datos("usura.datos", ex));
        }
    }
}

internal static class LecturaUsura
{
    public static TasaUsuraDto Dto(TasaUsura t)
    {
        var mensual = (Math.Pow(1 + (double)t.TasaEfectivaAnualPct / 100, 1.0 / 12) - 1) * 100;
        return new TasaUsuraDto(
            t.VigenciaDesde, t.VigenciaHasta, t.TasaEfectivaAnualPct, decimal.Round((decimal)mensual, 3), t.Fuente, t.ActualizadoEn);
    }
}
