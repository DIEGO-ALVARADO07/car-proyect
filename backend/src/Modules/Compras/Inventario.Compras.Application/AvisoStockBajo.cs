using Inventario.SharedKernel.Application;

namespace Inventario.Compras.Application;

/// <summary>
/// RF-NOT-08: STOCK_BAJO agrupado: un solo aviso con los productos en o bajo su mínimo, como máximo
/// uno cada X horas (parámetro horas_agrupacion de la regla, 12 por defecto).
/// </summary>
public sealed class AvisoStockBajo(IComprasDbContext db, INotificador notificador, TimeProvider clock) : ITareaProgramada
{
    public string Nombre => "compras.stock_bajo";

    public async Task EjecutarAsync(DateOnly hoy, CancellationToken ct)
    {
        var regla = await notificador.ReglaAsync(EventosNotificacion.StockBajo, ct);
        if (!regla.Activa) return;

        var faltantes = await ConsultaFaltantes.CalcularAsync(db, new FaltantesQuery(null, null, null, null, null, null, false), ct);
        if (faltantes.Count == 0) return;

        var horas = (long)Math.Clamp(regla.Numero("horas_agrupacion", 12), 1, 168);
        var bloque = clock.GetUtcNow().ToUnixTimeSeconds() / (horas * 3600);
        var referencias = string.Join(", ", faltantes.Take(5).Select(f => f.Referencia));
        await notificador.NotificarAsync(new Aviso(EventosNotificacion.StockBajo, "Productos bajo el mínimo",
            $"{faltantes.Count} {(faltantes.Count == 1 ? "producto está" : "productos están")} en o por debajo del stock mínimo: "
            + $"{referencias}{(faltantes.Count > 5 ? " y otros" : "")}.")
        {
            EntidadTipo = "faltantes", Clave = $"stock:{horas}:{bloque}",
        }, ct);
    }
}
