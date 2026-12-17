using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;

namespace Inventario.Cartera.Application;

/// <summary>
/// RF-REP-01 y RF-CAR-14: la cartera en Excel con los filtros del listado, y una hoja con el saldo
/// por edades de mora (al día, 1–30, 31–60, 61–90 y más de 90 días).
/// </summary>
public sealed class ExportarCarteraHandler(ListarCreditosHandler listar, IGeneradorExcel excel)
{
    public static readonly IReadOnlyList<string> Edades = ["Al día", "1 a 30 días", "31 a 60 días", "61 a 90 días", "Más de 90 días"];

    public async Task<Result<byte[]>> HandleAsync(CreditosQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        var resultado = await listar.HandleAsync(query with { Exportar = true }, ct);
        if (!resultado.IsSuccess) return Result.Failure<byte[]>(resultado.Error!);
        var creditos = resultado.Value.Items;

        var filas = creditos.Select(c => new object?[]
        {
            c.VentaNumero, c.ClienteNombre, c.ClienteDocumento, c.ResponsableNombre, c.ValorTotal, c.Saldo, c.ProximaCuotaFecha,
            c.ProximaCuotaValor, c.DiasMora, Edad(c.DiasMora, c.Estado), Exportacion.Texto(c.Estado),
        }).ToList();

        var activos = creditos.Where(c => c.Estado is EstadoCredito.AlDia or EstadoCredito.Vencido).ToList();
        var porEdad = Edades.Select(edad =>
        {
            var grupo = activos.Where(c => Edad(c.DiasMora, c.Estado) == edad).ToList();
            return new object?[] { edad, grupo.Count, grupo.Sum(c => c.Saldo) };
        }).ToList();
        porEdad.Add(["TOTAL", activos.Count, activos.Sum(c => c.Saldo)]);

        return Result.Success(excel.Libro(
        [
            new HojaExcel("Créditos",
                ["Venta", "Cliente", "Documento", "Responsable", "Valor total", "Saldo", "Próxima cuota", "Valor próxima cuota",
                    "Días de mora", "Edad de mora", "Estado"], filas),
            new HojaExcel("Por edades", ["Edad de mora", "Créditos", "Saldo"], porEdad),
        ]));
    }

    public static string Edad(int diasMora, EstadoCredito estado) => estado is not (EstadoCredito.AlDia or EstadoCredito.Vencido) ? "—"
        : diasMora switch
        {
            <= 0 => Edades[0],
            <= 30 => Edades[1],
            <= 60 => Edades[2],
            <= 90 => Edades[3],
            _ => Edades[4],
        };
}
