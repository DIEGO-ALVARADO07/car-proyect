using System.Text.RegularExpressions;
using Inventario.SharedKernel.Domain;

namespace Inventario.Catalogo.Domain;

/// <summary>Vehículo en el que sirve un repuesto (lo que envía el usuario).</summary>
/// <param name="AnioDesde">Sin año desde: sirve para todos los modelos hasta <paramref name="AnioHasta"/>.</param>
/// <param name="AnioHasta">Sin año hasta: sirve desde <paramref name="AnioDesde"/> en adelante.</param>
public sealed record DatosCompatibilidad(
    string MarcaVehiculo,
    string? LineaModelo = null,
    int? AnioDesde = null,
    int? AnioHasta = null,
    string? Motor = null,
    string? Nota = null);

/// <summary>
/// RF-CAT-03: un vehículo compatible con el repuesto (marca, línea, rango de años, motor).
/// Permite buscar "pastillas spark 2015". Pertenece al agregado <see cref="Producto"/>.
/// </summary>
public sealed partial class CompatibilidadVehicular : Entity, ITenantEntity
{
    public const int MaxMarca = 60;
    public const int MaxLinea = 80;
    public const int MaxMotor = 40;
    public const int MaxNota = 200;
    public const int AnioMinimo = 1900;

    public Guid TenantId { get; private set; }
    public Guid ProductoId { get; private set; }
    public string MarcaVehiculo { get; private set; } = null!;
    public string? LineaModelo { get; private set; }
    public short? AnioDesde { get; private set; }
    public short? AnioHasta { get; private set; }
    public string? Motor { get; private set; }
    public string? Nota { get; private set; }

    private CompatibilidadVehicular() { }

    internal CompatibilidadVehicular(Producto producto, DatosCompatibilidad datos, DateTimeOffset ahora)
    {
        TenantId = producto.TenantId;
        ProductoId = producto.Id;
        Aplicar(datos, ahora);
    }

    internal void Aplicar(DatosCompatibilidad datos, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(datos);

        // Se acepta el año del próximo modelo (los carros salen con el año siguiente).
        var anioMaximo = ahora.Year + 2;
        foreach (var anio in new[] { datos.AnioDesde, datos.AnioHasta })
        {
            if (anio is { } a && (a < AnioMinimo || a > anioMaximo))
                throw new DomainException($"El año debe estar entre {AnioMinimo} y {anioMaximo}.");
        }
        if (datos.AnioDesde > datos.AnioHasta)
            throw new DomainException("El año desde no puede ser mayor que el año hasta.");

        MarcaVehiculo = Limpiar(datos.MarcaVehiculo, MaxMarca, "La marca del vehículo")
            ?? throw new DomainException("La marca del vehículo es obligatoria.");
        LineaModelo = Limpiar(datos.LineaModelo, MaxLinea, "La línea o modelo");
        AnioDesde = (short?)datos.AnioDesde;
        AnioHasta = (short?)datos.AnioHasta;
        Motor = Limpiar(datos.Motor, MaxMotor, "El motor");
        Nota = Texto.Opcional(datos.Nota, MaxNota, "La nota");
    }

    /// <summary>true si describe el mismo vehículo (sin importar mayúsculas ni la nota).</summary>
    internal bool MismoVehiculo(CompatibilidadVehicular otra) =>
        string.Equals(MarcaVehiculo, otra.MarcaVehiculo, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(LineaModelo, otra.LineaModelo, StringComparison.OrdinalIgnoreCase) &&
        AnioDesde == otra.AnioDesde && AnioHasta == otra.AnioHasta &&
        string.Equals(Motor, otra.Motor, StringComparison.OrdinalIgnoreCase);

    /// <summary>Quita espacios a los lados y repetidos en medio ("Spark   GT" = "Spark GT").</summary>
    private static string? Limpiar(string? valor, int maximo, string campo) =>
        Texto.Opcional(valor is null ? null : EspaciosRepetidos().Replace(valor, " "), maximo, campo);

    [GeneratedRegex(@"\s+")]
    private static partial Regex EspaciosRepetidos();
}
