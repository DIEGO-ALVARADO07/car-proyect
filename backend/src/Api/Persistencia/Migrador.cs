using Inventario.Caja.Infrastructure.Persistence;
using Inventario.Calendario.Infrastructure.Persistence;
using Inventario.Cartera.Infrastructure.Persistence;
using Inventario.Catalogo.Infrastructure.Persistence;
using Inventario.Compras.Infrastructure.Persistence;
using Inventario.Existencias.Infrastructure.Persistence;
using Inventario.Importacion.Infrastructure.Persistence;
using Inventario.Notificaciones.Infrastructure.Persistence;
using Inventario.Plataforma.Infrastructure.Persistence;
using Inventario.Proveedores.Infrastructure.Persistence;
using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Infrastructure.Persistence;
using Inventario.Ventas.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Api.Persistencia;

/// <summary>
/// Modo "migrar" (D-41): aplica las migraciones que falten de todos los módulos y termina, sin arrancar la
/// API. Es un paso aparte porque usa el administrador de la base: la API que atiende a los usuarios nunca
/// tiene esa conexión. Repetirlo no hace nada si la base ya está al día.
/// </summary>
public static class Migrador
{
    public const string Comando = "migrar";

    /// <summary>
    /// Todos los módulos con tablas, en orden: Plataforma va primero (crea las empresas y las funciones de
    /// seguridad) y cada uno va después de los módulos a los que apunta. Un módulo nuevo se agrega aquí.
    /// </summary>
    private static readonly (string Modulo, Func<string, DbContext> Crear)[] Modulos =
    [
        (PlataformaDbContext.Modulo, c => new PlataformaDbContext(Opciones<PlataformaDbContext>(c, PlataformaDbContext.Modulo), new TenantContextSistema())),
        (ProveedoresDbContext.Modulo, c => new ProveedoresDbContext(Opciones<ProveedoresDbContext>(c, ProveedoresDbContext.Modulo), new TenantContextSistema())),
        (CatalogoDbContext.Modulo, c => new CatalogoDbContext(Opciones<CatalogoDbContext>(c, CatalogoDbContext.Modulo), new TenantContextSistema())),
        (ExistenciasDbContext.Modulo, c => new ExistenciasDbContext(Opciones<ExistenciasDbContext>(c, ExistenciasDbContext.Modulo), new TenantContextSistema())),
        (ImportacionDbContext.Modulo, c => new ImportacionDbContext(Opciones<ImportacionDbContext>(c, ImportacionDbContext.Modulo), new TenantContextSistema())),
        (CajaDbContext.Modulo, c => new CajaDbContext(Opciones<CajaDbContext>(c, CajaDbContext.Modulo), new TenantContextSistema())),
        (VentasDbContext.Modulo, c => new VentasDbContext(Opciones<VentasDbContext>(c, VentasDbContext.Modulo), new TenantContextSistema())),
        (CarteraDbContext.Modulo, c => new CarteraDbContext(Opciones<CarteraDbContext>(c, CarteraDbContext.Modulo), new TenantContextSistema())),
        (ComprasDbContext.Modulo, c => new ComprasDbContext(Opciones<ComprasDbContext>(c, ComprasDbContext.Modulo), new TenantContextSistema())),
        (CalendarioDbContext.Modulo, c => new CalendarioDbContext(Opciones<CalendarioDbContext>(c, CalendarioDbContext.Modulo), new TenantContextSistema())),
        (NotificacionesDbContext.Modulo, c => new NotificacionesDbContext(Opciones<NotificacionesDbContext>(c, NotificacionesDbContext.Modulo), new TenantContextSistema())),
    ];

    /// <returns>Código de salida del programa: 0 si la base quedó al día.</returns>
    public static async Task<int> EjecutarAsync(CancellationToken ct = default)
    {
        try
        {
            var total = await AplicarAsync(ConexionAdministrador.Leer(), Console.Out, ct);
            await Console.Out.WriteLineAsync(total == 0 ? "La base de datos ya estaba al día." : $"Listo: {total} migraciones aplicadas.");
            return 0;
        }
#pragma warning disable CA1031 // Cualquier fallo se muestra y se devuelve como código de salida: quien lo llama no debe seguir.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            await Console.Error.WriteLineAsync($"No se pudieron aplicar las migraciones: {ex.GetBaseException().Message}");
            await Console.Error.WriteLineAsync(ex.ToString());
            return 1;
        }
    }

    /// <returns>Cuántas migraciones faltaban.</returns>
    public static async Task<int> AplicarAsync(string conexion, TextWriter salida, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(salida);
        var total = 0;
        foreach (var (modulo, crear) in Modulos)
        {
            await using var db = crear(conexion);
            // Crear un índice o recalcular una tabla grande puede pasar de los 30 segundos normales.
            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(30));
            var faltan = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
            if (faltan.Count > 0) await salida.WriteLineAsync($"· {modulo}: {string.Join(", ", faltan)}");
            await db.Database.MigrateAsync(ct);
            total += faltan.Count;
        }
        return total;
    }

    private static DbContextOptions<TContext> Opciones<TContext>(string conexion, string modulo) where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>();
        options.UseInventarioNpgsql(conexion, modulo);
        return options.Options;
    }
}
