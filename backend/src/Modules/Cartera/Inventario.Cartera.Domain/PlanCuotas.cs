using Inventario.SharedKernel.Domain;

namespace Inventario.Cartera.Domain;

/// <summary>Una cuota del plan: capital + interés (RF-CAR-24).</summary>
public sealed record CuotaPlan(int Numero, DateOnly FechaVencimiento, decimal Capital, decimal Interes)
{
    public decimal Valor => Capital + Interes;
}

/// <param name="TasaEfectivaAnualPct">
/// Tasa efectiva anual REAL del plan (la que iguala las cuotas con el capital prestado en sus fechas).
/// Es la que se compara con la tasa de usura (RN-19).
/// </param>
public sealed record PlanCuotas(IReadOnlyList<CuotaPlan> Cuotas, decimal Capital, decimal InteresTotal, decimal TasaEfectivaAnualPct)
{
    public decimal Total => Capital + InteresTotal;
    public DateOnly FechaVencimientoFinal => Cuotas[^1].FechaVencimiento;
}

/// <summary>
/// RF-CAR-03 / RF-CAR-24: arma el plan de cuotas de un capital financiado.
/// <list type="bullet">
/// <item>Sin interés: el capital se reparte por igual.</item>
/// <item>Simple sobre saldo: cuota fija; cada cuota paga el interés del saldo que se debe en su
/// periodo (según los días reales del periodo) y el resto abona a capital.</item>
/// <item>Fijo sobre el total: tasa mensual × capital × meses del plazo, repartido por igual.</item>
/// </list>
/// Los centavos que sobran por redondeo van a la última cuota.
/// </summary>
public static class CalculadoraPlan
{
    public const int MaxCuotas = 60;

    /// <summary>Plazo máximo entre la venta y la última cuota.</summary>
    public const int MaxDiasPlazo = 5 * 366;

    public static PlanCuotas Calcular(
        decimal capital, TipoInteres tipo, decimal tasaMensualPct, int numeroCuotas, FrecuenciaCuotas frecuencia,
        DateOnly fechaInicio, DateOnly primerVencimiento)
    {
        if (capital <= 0) throw new DomainException("El valor a financiar debe ser mayor que cero.");
        if (decimal.Round(capital, 2) != capital) throw new DomainException("El valor a financiar admite máximo 2 decimales.");
        if (!Enum.IsDefined(frecuencia)) throw new DomainException("La frecuencia de las cuotas no es válida.");
        if (!Enum.IsDefined(tipo)) throw new DomainException("El tipo de interés no es válido.");
        if (numeroCuotas is < 1 or > MaxCuotas) throw new DomainException($"El número de cuotas debe estar entre 1 y {MaxCuotas}.");
        if (frecuencia == FrecuenciaCuotas.Unica && numeroCuotas != 1)
            throw new DomainException("Con frecuencia única el crédito tiene una sola cuota.");
        if (primerVencimiento <= fechaInicio)
            throw new DomainException("La fecha del primer vencimiento debe ser posterior a hoy.");

        var fechas = Fechas(primerVencimiento, numeroCuotas, frecuencia);
        if (fechas[^1].DayNumber - fechaInicio.DayNumber > MaxDiasPlazo)
            throw new DomainException("El plazo del crédito no puede pasar de 5 años.");

        var tasa = tipo == TipoInteres.Ninguno ? 0 : tasaMensualPct / 100;
        var cuotas = tipo switch
        {
            TipoInteres.SimpleSobreSaldo when tasa > 0 => SobreSaldo(capital, tasa, fechas, frecuencia, fechaInicio),
            TipoInteres.FijoSobreTotal when tasa > 0 => FijoSobreTotal(capital, tasa, fechas, fechaInicio),
            _ => [.. Repartir(capital, fechas.Length).Select((c, i) => new CuotaPlan(i + 1, fechas[i], c, 0))],
        };

        var interes = cuotas.Sum(c => c.Interes);
        return new PlanCuotas(cuotas, capital, interes, interes == 0 ? 0 : TasaEfectivaAnual(capital, cuotas, fechaInicio));
    }

    private static DateOnly[] Fechas(DateOnly primera, int n, FrecuenciaCuotas frecuencia) =>
        [.. Enumerable.Range(0, n).Select(k => frecuencia switch
        {
            FrecuenciaCuotas.Semanal => primera.AddDays(7 * k),
            FrecuenciaCuotas.Quincenal => primera.AddDays(15 * k),
            FrecuenciaCuotas.Mensual => primera.AddMonths(k),
            _ => primera,
        })];

    /// <summary>Cuota fija (sistema francés) con interés por los días reales de cada periodo.</summary>
    private static List<CuotaPlan> SobreSaldo(decimal capital, decimal tasaMensual, DateOnly[] fechas, FrecuenciaCuotas frecuencia, DateOnly inicio)
    {
        var diasPeriodo = frecuencia switch
        {
            FrecuenciaCuotas.Semanal => 7,
            FrecuenciaCuotas.Quincenal => 15,
            FrecuenciaCuotas.Mensual => 30,
            _ => fechas[0].DayNumber - inicio.DayNumber,
        };
        var n = fechas.Length;
        var ip = TasaDelPeriodo(tasaMensual, diasPeriodo);
        var cuotaFija = Redondear(capital * (decimal)(ip / (1 - Math.Pow(1 + ip, -n))));

        var cuotas = new List<CuotaPlan>(n);
        var saldo = capital;
        var anterior = inicio;
        for (var k = 0; k < n; k++)
        {
            var interes = Redondear(saldo * (decimal)TasaDelPeriodo(tasaMensual, fechas[k].DayNumber - anterior.DayNumber));
            var abono = k == n - 1 ? saldo : Math.Clamp(cuotaFija - interes, 0, saldo);
            cuotas.Add(new CuotaPlan(k + 1, fechas[k], abono, interes));
            saldo -= abono;
            anterior = fechas[k];
        }
        return cuotas;
    }

    private static List<CuotaPlan> FijoSobreTotal(decimal capital, decimal tasaMensual, DateOnly[] fechas, DateOnly inicio)
    {
        var meses = (fechas[^1].DayNumber - inicio.DayNumber) / 30m;
        var interes = Redondear(capital * tasaMensual * meses);
        var capitales = Repartir(capital, fechas.Length);
        var intereses = Repartir(interes, fechas.Length);
        return [.. fechas.Select((f, i) => new CuotaPlan(i + 1, f, capitales[i], intereses[i]))];
    }

    /// <summary>Tasa equivalente para un periodo de N días a partir de la tasa mensual (mes de 30 días).</summary>
    private static double TasaDelPeriodo(decimal tasaMensual, int dias) => Math.Pow(1 + (double)tasaMensual, dias / 30.0) - 1;

    /// <summary>Partes iguales; los centavos que sobran van a la última.</summary>
    private static decimal[] Repartir(decimal valor, int partes)
    {
        var resultado = new decimal[partes];
        var parte = decimal.Round(valor / partes, 2, MidpointRounding.ToZero);
        for (var i = 0; i < partes; i++) resultado[i] = parte;
        resultado[^1] += valor - parte * partes;
        return resultado;
    }

    /// <summary>
    /// Tasa efectiva anual x que cumple Σ cuota_k / (1 + x)^(días_k / 365) = capital. Se resuelve
    /// por bisección (la suma baja cuando x sube).
    /// </summary>
    private static decimal TasaEfectivaAnual(decimal capital, IReadOnlyList<CuotaPlan> cuotas, DateOnly inicio)
    {
        double ValorPresente(double x) => cuotas.Sum(c => (double)c.Valor / Math.Pow(1 + x, (c.FechaVencimiento.DayNumber - inicio.DayNumber) / 365.0));

        double bajo = 0, alto = 100; // 0 % a 10.000 % efectivo anual
        for (var i = 0; i < 200; i++)
        {
            var medio = (bajo + alto) / 2;
            if (ValorPresente(medio) > (double)capital) bajo = medio;
            else alto = medio;
        }
        return Math.Min(decimal.Round((decimal)(alto * 100), 3), 999.999m);
    }

    private static decimal Redondear(decimal valor) => decimal.Round(valor, 2, MidpointRounding.AwayFromZero);
}
