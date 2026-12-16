using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Inventario.Compras.Application;

/// <summary>Una línea de producto leída de la factura.</summary>
/// <param name="Renglon">Número del renglón en el texto del PDF (para ubicarla).</param>
/// <param name="ProductoId">Producto reconocido por la referencia; null = no se reconoció (RF-COM-11).</param>
/// <param name="Cantidad">null = no se pudo leer.</param>
/// <param name="CostoUnitario">Valor unitario antes de impuestos (con el descuento de la línea, si lo trae); null = no se pudo leer.</param>
/// <param name="Cuadra">true = se comprobó cantidad × valor unitario = total de la línea.</param>
public sealed record LineaLeida(
    int Renglon, string? Referencia, string? Descripcion, decimal? Cantidad, decimal? CostoUnitario, Guid? ProductoId, bool Cuadra);

/// <param name="Total">Total a pagar impreso (con impuestos).</param>
public sealed record FacturaLeida(
    string? Numero, DateOnly? Fecha, decimal? Subtotal, decimal? Total, IReadOnlyList<LineaLeida> Lineas, IReadOnlyList<string> Advertencias);

/// <summary>
/// RF-COM-09: lectura GENÉRICA de una factura a partir de su texto, sin plantilla por proveedor.
/// <list type="bullet">
/// <item>Encabezado: número ("Factura … No. FE-123"), fecha de emisión (no la de vencimiento), subtotal y total a pagar.</item>
/// <item>Líneas: un renglón es una línea de producto si trae una referencia conocida (la que usa ese
/// proveedor o la propia del producto) o si trae cantidad × valor unitario = total de la línea.</item>
/// <item>Números en formato colombiano (1.250,50) o internacional (1,250.50); "1.000" puede ser mil o uno.</item>
/// </list>
/// Lo que no se puede leer queda en blanco con una advertencia: el empleado lo completa en la revisión (RN-27).
/// </summary>
public static partial class InterpreteFactura
{
    private const decimal MaxCantidad = 100_000m;

    /// <summary>Clave para comparar referencias: solo letras y números, en mayúsculas ("15400-plm a02" = "15400PLMA02").</summary>
    public static string Normalizar(string referencia)
    {
        ArgumentNullException.ThrowIfNull(referencia);
        var sb = new StringBuilder(referencia.Length);
        foreach (var c in referencia.Normalize(NormalizationForm.FormD))
        {
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }

    /// <param name="refsProveedor">Referencia normalizada que usa ESTE proveedor → producto (se prefiere).</param>
    /// <param name="refsPropias">Referencia normalizada del producto en el catálogo → producto.</param>
    public static FacturaLeida Interpretar(
        TextoPdf texto, IReadOnlyDictionary<string, Guid> refsProveedor, IReadOnlyDictionary<string, Guid> refsPropias)
    {
        ArgumentNullException.ThrowIfNull(texto);
        ArgumentNullException.ThrowIfNull(refsProveedor);
        ArgumentNullException.ThrowIfNull(refsPropias);

        var advertencias = new List<string>();
        if (!texto.TieneTexto)
        {
            advertencias.Add("El PDF no tiene texto que se pueda leer (parece escaneado o una foto). Escriba las líneas mirando el PDF; "
                + "la lectura de facturas escaneadas (OCR) se activará más adelante.");
            return new FacturaLeida(null, null, null, null, [], advertencias);
        }

        var renglones = texto.Renglones;
        var claves = renglones.Select(SinTildes).ToList();
        var numero = BuscarNumero(claves);
        var fecha = BuscarFecha(claves);
        var (subtotal, total) = BuscarTotales(renglones, claves);

        var lineas = new List<LineaLeida>();
        for (var i = 0; i < renglones.Count; i++)
        {
            if (LeerLinea(i + 1, renglones[i], claves[i], refsProveedor, refsPropias) is { } linea) lineas.Add(linea);
        }

        if (numero is null) advertencias.Add("No se encontró el número de la factura: escríbalo en la revisión.");
        if (fecha is null) advertencias.Add("No se encontró la fecha de la factura.");
        if (total is null) advertencias.Add("No se encontró el total a pagar de la factura: escríbalo en la revisión.");
        if (lineas.Count == 0)
            advertencias.Add("No se reconoció ninguna línea de productos: escríbalas en la revisión mirando el PDF.");

        foreach (var l in lineas.Where(l => !l.Cuadra))
        {
            advertencias.Add(l.Cantidad is null || l.CostoUnitario is null
                ? $"Renglón {l.Renglon} ({l.Referencia ?? l.Descripcion}): no se leyó la cantidad o el costo; escríbalos."
                : $"Renglón {l.Renglon} ({l.Referencia ?? l.Descripcion}): no se pudo comprobar cantidad × valor = total; revise la cantidad y el costo.");
        }

        var suma = lineas.Where(l => l.Cantidad is not null && l.CostoUnitario is not null).Sum(l => l.Cantidad!.Value * l.CostoUnitario!.Value);
        if (lineas.Count > 0 && (subtotal ?? total) is { } referencia && !Cuadra(suma, subtotal, total))
            advertencias.Add($"La suma de las líneas leídas ({Pesos(suma)}) no coincide con el {(subtotal is null ? "total" : "subtotal")} "
                + $"de la factura ({Pesos(referencia)}): puede faltar alguna línea.");

        return new FacturaLeida(numero, fecha, subtotal, total, lineas, advertencias);
    }

    // ---------- Encabezado ----------

    private static string? BuscarNumero(List<string> claves)
    {
        // Primero renglón por renglón; luego "Factura electrónica de venta" con "No. FEV 123" en el siguiente.
        foreach (var unido in new[] { false, true })
        {
            for (var i = 0; i < claves.Count; i++)
            {
                if (unido && i + 1 >= claves.Count) break;
                var c = unido ? claves[i] + " " + claves[i + 1] : claves[i];
                if (c.Contains("total", StringComparison.Ordinal)) continue;
                var m = NumeroFactura().Match(c);
                if (!m.Success) m = NumeroDeFactura().Match(c);
                if (m.Success)
                    return Regex.Replace(m.Groups["num"].Value.Trim(), "\\s+", "", RegexOptions.None, TimeSpan.FromSeconds(1)).ToUpperInvariant();
            }
        }
        return null;
    }

    /// <summary>
    /// La fecha que sigue a una etiqueta "fecha …" que no sea de vencimiento, pago ni entrega
    /// ("Fecha de emisión: 10/12/2026  Fecha de vencimiento: 08/02/2027" → 10/12/2026).
    /// Sin etiqueta: la primera fecha del encabezado.
    /// </summary>
    private static DateOnly? BuscarFecha(List<string> claves)
    {
        DateOnly? elegida = null, primera = null;
        var prioridad = 0;
        for (var i = 0; i < claves.Count; i++)
        {
            var c = claves[i];
            var fechas = FechasEn(c).ToList();
            if (i < 40 && fechas.Count > 0) primera ??= fechas[0].Fecha;

            // "Fecha de emisión" sola y la fecha en el renglón siguiente.
            if (fechas.Count == 0 && c.Contains("fecha", StringComparison.Ordinal) && i + 1 < claves.Count)
            {
                var siguiente = FechasEn(claves[i + 1]).FirstOrDefault();
                if (siguiente.Fecha != default) Elegir(c[c.LastIndexOf("fecha", StringComparison.Ordinal)..], siguiente.Fecha);
                continue;
            }

            foreach (var (fecha, inicio) in fechas)
            {
                var antes = c[..inicio];
                var etiqueta = antes.LastIndexOf("fecha", StringComparison.Ordinal);
                if (etiqueta >= 0) Elegir(antes[etiqueta..], fecha);
            }
        }
        return elegida ?? primera;

        void Elegir(string etiqueta, DateOnly fecha)
        {
            string[] descartar = ["venc", "limite", "pago", "entrega", "vto"];
            if (descartar.Any(d => etiqueta.Contains(d, StringComparison.Ordinal))) return;
            string[] emision = ["emision", "expedicion", "factura", "generacion", "elaboracion"];
            var p = emision.Any(e => etiqueta.Contains(e, StringComparison.Ordinal)) ? 2 : 1;
            if (p <= prioridad) return;
            prioridad = p;
            elegida = fecha;
        }
    }

    private static IEnumerable<(DateOnly Fecha, int Inicio)> FechasEn(string clave)
    {
        foreach (Match m in Fechas().Matches(clave))
        {
            int dia, mes, anio;
            if (m.Groups["y1"].Success)
            {
                (anio, mes, dia) = (Entero(m.Groups["y1"]), Entero(m.Groups["m1"]), Entero(m.Groups["d1"]));
            }
            else if (m.Groups["d2"].Success)
            {
                (dia, mes, anio) = (Entero(m.Groups["d2"]), Entero(m.Groups["m2"]), Entero(m.Groups["y2"]));
                // Formato de EE. UU. (mm/dd/aaaa) solo si el "mes" no puede ser mes.
                if (mes > 12 && dia <= 12) (dia, mes) = (mes, dia);
            }
            else
            {
                (dia, mes, anio) = (Entero(m.Groups["d3"]), Mes(m.Groups["m3"].Value), Entero(m.Groups["y3"]));
            }
            if (anio is >= 2000 and <= 2100 && mes is >= 1 and <= 12 && dia >= 1 && dia <= DateTime.DaysInMonth(anio, mes))
                yield return (new DateOnly(anio, mes, dia), m.Index);
        }
    }

    private static int Entero(Group g) => int.Parse(g.Value, CultureInfo.InvariantCulture);

    private static int Mes(string texto) => texto[..3] switch
    {
        "ene" => 1, "feb" => 2, "mar" => 3, "abr" => 4, "may" => 5, "jun" => 6,
        "jul" => 7, "ago" => 8, "sep" or "set" => 9, "oct" => 10, "nov" => 11, "dic" => 12, _ => 0,
    };

    private static (decimal? Subtotal, decimal? Total) BuscarTotales(IReadOnlyList<string> renglones, List<string> claves)
    {
        decimal? subtotal = null, total = null;
        var prioridad = 0;
        for (var i = 0; i < claves.Count; i++)
        {
            var c = claves[i];
            var tipo = TipoTotal(c);
            if (tipo == 0) continue;

            // El valor va en el mismo renglón o, si la etiqueta está sola, en el siguiente.
            var valor = UltimoValor(renglones[i])
                ?? (Tokens(renglones[i]).Count <= 4 && i + 1 < renglones.Count && TipoTotal(claves[i + 1]) == 0 ? UltimoValor(renglones[i + 1]) : null);
            if (valor is not { } v || v <= 0) continue;

            if (tipo == -1) subtotal = v; // el último subtotal impreso
            else if (tipo > prioridad || (tipo == prioridad && v > total))
            {
                prioridad = tipo;
                total = v;
            }
        }
        return (subtotal, total);
    }

    /// <summary>-1 = subtotal; 2 = total a pagar; 1 = "total" a secas; 0 = otro renglón.</summary>
    private static int TipoTotal(string c)
    {
        if (c.Contains("subtotal", StringComparison.Ordinal) || c.Contains("sub total", StringComparison.Ordinal)
            || c.Contains("total bruto", StringComparison.Ordinal) || c.Contains("valor bruto", StringComparison.Ordinal)) return -1;
        if (!c.Contains("total", StringComparison.Ordinal) && !c.Contains("a pagar", StringComparison.Ordinal)) return 0;
        string[] otros = ["iva", "impuesto", "impuestos", "descuento", "descuentos", "items", "item", "unidades", "cantidad", "articulos",
            "referencias", "lineas", "peso", "abonos", "anticipo"];
        var palabras = Palabras().Matches(c).Select(m => m.Value).ToList();
        if (palabras.Any(p => otros.Contains(p) || p.StartsWith("rete", StringComparison.Ordinal))) return 0;
        return c.Contains("a pagar", StringComparison.Ordinal) || c.Contains("total factura", StringComparison.Ordinal)
            || c.Contains("valor total", StringComparison.Ordinal) || c.Contains("total neto", StringComparison.Ordinal)
            || c.Contains("gran total", StringComparison.Ordinal) || c.Contains("total general", StringComparison.Ordinal) ? 2 : 1;
    }

    private static decimal? UltimoValor(string renglon)
    {
        var numeros = Tokens(renglon).Where(t => t.Numero is not null && !t.EsPorcentaje).ToList();
        return numeros.Count == 0 ? null : numeros[^1].Numero!.Valores[0];
    }

    // ---------- Líneas ----------

    private static LineaLeida? LeerLinea(
        int numero, string renglon, string clave, IReadOnlyDictionary<string, Guid> refsProveedor, IReadOnlyDictionary<string, Guid> refsPropias)
    {
        var tokens = Tokens(renglon);
        if (tokens.Count < 2) return null;

        var calculo = BuscarCalculo(tokens);
        var usados = calculo?.Usados ?? [];
        var referencia = BuscarReferencia(tokens, usados, refsProveedor) ?? BuscarReferencia(tokens, usados, refsPropias);

        if (referencia is null)
        {
            // Sin referencia conocida: es una línea de producto solo si cuadra cantidad × valor = total
            // y no es un renglón de totales, impuestos o encabezado.
            if (calculo is null || TipoTotal(clave) != 0 || EsRenglonDeResumen(clave)) return null;
            if (!tokens.Any(t => t.Numero is null && t.Texto.Count(char.IsLetter) >= 3)) return null;
        }

        var refUsados = referencia?.Usados ?? [];
        var codigo = referencia?.Texto ?? CodigoProbable(tokens, usados);
        var descripcion = string.Join(' ', tokens
            .Where((t, i) => !usados.Contains(i) && !refUsados.Contains(i) && t.Texto != codigo && t.Texto.Any(char.IsLetter))
            .Select(t => t.Texto))
            .Trim();

        decimal? cantidad = calculo?.Cantidad, costo = calculo?.Costo;
        if (calculo is null) (cantidad, costo) = SinCalculo(tokens, refUsados);

        return new LineaLeida(
            numero, codigo, descripcion.Length == 0 ? null : Recortar(descripcion, 300),
            cantidad, costo is { } c ? decimal.Round(c, 2, MidpointRounding.AwayFromZero) : null, referencia?.ProductoId, calculo is not null);
    }

    private sealed record Calculo(decimal Cantidad, decimal Costo, HashSet<int> Usados);

    /// <summary>
    /// Busca, de derecha a izquierda, tres números del renglón con cantidad × valor unitario = total
    /// (también con el descuento o el IVA de la línea en porcentaje). El total suele ser la última columna.
    /// </summary>
    private static Calculo? BuscarCalculo(List<Token> tokens)
    {
        var numeros = tokens.Select((t, i) => (t, i)).Where(x => x.t.Numero is not null && !x.t.EsPorcentaje).ToList();
        var porcentajes = tokens.Where(t => t.EsPorcentaje && t.Numero is not null)
            .Select(t => t.Numero!.Valores[0]).Where(p => p is > 0 and < 100).ToList();

        for (var k = numeros.Count - 1; k >= 2; k--)
        {
            for (var a = 0; a < k; a++)
            {
                for (var b = a + 1; b < k; b++)
                {
                    foreach (var x in numeros[a].t.Numero!.Valores)
                    foreach (var y in numeros[b].t.Numero!.Valores)
                    foreach (var total in numeros[k].t.Numero!.Valores)
                    {
                        if (x <= 0 || y <= 0 || total <= 0) continue;
                        // La cantidad es la que puede serlo: entera antes que con decimales; entre dos enteras, la menor.
                        var xPrimero = EsCantidad(x) && (!EsCantidad(y) || (EsEntero(x) && (!EsEntero(y) || x <= y)));
                        var (cantidad, unitario) = xPrimero ? (x, y) : (y, x);
                        if (!EsCantidad(cantidad)) continue;

                        var bruto = cantidad * unitario;
                        decimal? costo = Cerca(bruto, total) ? unitario : null;
                        foreach (var p in porcentajes)
                        {
                            if (costo is not null) break;
                            if (Cerca(bruto * (1 - p / 100), total)) costo = total / cantidad; // descuento: costo neto
                            else if (Cerca(bruto * (1 + p / 100), total)) costo = unitario;    // IVA incluido en el total
                        }
                        if (costo is { } c) return new Calculo(cantidad, c, [numeros[a].i, numeros[b].i, numeros[k].i]);
                    }
                }
            }
        }
        return null;
    }

    /// <summary>Línea con referencia conocida pero sin cuenta que cuadre: primer entero pequeño = cantidad, el siguiente = costo.</summary>
    private static (decimal? Cantidad, decimal? Costo) SinCalculo(List<Token> tokens, HashSet<int> refUsados)
    {
        var numeros = tokens.Where((t, i) => !refUsados.Contains(i) && t.Numero is not null && !t.EsPorcentaje)
            .Select(t => t.Numero!.Valores[0]).ToList();
        var indice = numeros.FindIndex(n => EsEntero(n) && n is > 0 and <= 9_999);
        if (indice < 0) return (null, null);
        var costo = numeros.Skip(indice + 1).Where(n => n > 0).Cast<decimal?>().FirstOrDefault();
        return (numeros[indice], costo);
    }

    private sealed record Referencia(string Texto, Guid ProductoId, HashSet<int> Usados);

    /// <summary>Un token, o dos seguidos ("15400 PLM"), que coincide con una referencia conocida.</summary>
    private static Referencia? BuscarReferencia(List<Token> tokens, HashSet<int> usados, IReadOnlyDictionary<string, Guid> refs)
    {
        if (refs.Count == 0) return null;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (usados.Contains(i) || !PuedeSerReferencia(tokens[i])) continue;
            var sola = Normalizar(tokens[i].Texto);
            if (sola.Length >= 2 && refs.TryGetValue(sola, out var id) && id != Guid.Empty)
                return new Referencia(tokens[i].Texto, id, [i]);

            if (i + 1 < tokens.Count && !usados.Contains(i + 1) && PuedeSerReferencia(tokens[i + 1]))
            {
                var doble = sola + Normalizar(tokens[i + 1].Texto);
                if (doble.Length >= 4 && refs.TryGetValue(doble, out id) && id != Guid.Empty)
                    return new Referencia($"{tokens[i].Texto} {tokens[i + 1].Texto}", id, [i, i + 1]);
            }
        }
        return null;
    }

    /// <summary>Un valor en pesos con separadores ("45.000", "$1.250,00") o un porcentaje no son referencias.</summary>
    private static bool PuedeSerReferencia(Token t) =>
        !t.EsPorcentaje && !t.Texto.Contains('$', StringComparison.Ordinal) && !(t.Numero is not null && ConSeparadores().IsMatch(t.Texto));

    /// <summary>Referencia de una línea no reconocida: un código con letras y números, o de 4 o más dígitos, entre los primeros tokens.</summary>
    private static string? CodigoProbable(List<Token> tokens, HashSet<int> usados)
    {
        foreach (var (t, i) in tokens.Select((t, i) => (t, i)).Take(5))
        {
            if (usados.Contains(i) || !PuedeSerReferencia(t)) continue;
            var n = Normalizar(t.Texto);
            if (n.Length is < 3 or > 40) continue;
            var conLetra = n.Any(char.IsLetter);
            var conDigito = n.Any(char.IsDigit);
            if ((conLetra && conDigito) || (!conLetra && n.Length >= 4)) return Recortar(t.Texto, 60);
        }
        return null;
    }

    private static bool EsRenglonDeResumen(string clave)
    {
        string[] palabras = ["nit", "telefono", "tel", "direccion", "resolucion", "cufe", "autorizacion", "rango", "vigencia", "pagina"];
        var encontradas = Palabras().Matches(clave).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);
        return palabras.Any(encontradas.Contains);
    }

    private static bool EsCantidad(decimal x) => x is > 0 and <= MaxCantidad && decimal.Round(x, 3) == x;

    private static bool EsEntero(decimal x) => decimal.Truncate(x) == x;

    private static bool Cerca(decimal calculado, decimal impreso) =>
        Math.Abs(calculado - impreso) <= Math.Max(1m, impreso * 0.002m);

    private static bool Cuadra(decimal suma, decimal? subtotal, decimal? total)
    {
        static bool Igual(decimal a, decimal b) => Math.Abs(a - b) <= Math.Max(1m, b * 0.01m);
        return (subtotal is { } s && Igual(suma, s))
            || (total is { } t && (Igual(suma, t) || Igual(suma * 1.19m, t) || Igual(suma * 1.05m, t)));
    }

    // ---------- Números y textos ----------

    /// <summary>Valores posibles de un número impreso: "1.000" puede ser mil (miles con punto) o uno (3 decimales).</summary>
    private sealed record Numero(decimal[] Valores);

    private sealed record Token(string Texto, Numero? Numero, bool EsPorcentaje);

    private static List<Token> Tokens(string renglon)
    {
        var partes = renglon.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var tokens = new List<Token>(partes.Length);
        foreach (var parte in partes)
        {
            if (parte == "%" && tokens.Count > 0 && tokens[^1].Numero is not null)
            {
                tokens[^1] = tokens[^1] with { EsPorcentaje = true };
                continue;
            }
            var limpio = parte.TrimStart('$').TrimEnd(':', ';');
            var porcentaje = limpio.EndsWith('%');
            if (porcentaje) limpio = limpio[..^1];
            tokens.Add(new Token(parte, LeerNumero(limpio), porcentaje));
        }
        return tokens;
    }

    private static Numero? LeerNumero(string texto)
    {
        if (texto.Length == 0 || texto.Length > 20 || !FormatoNumero().IsMatch(texto)) return null;

        var punto = texto.LastIndexOf('.');
        var coma = texto.LastIndexOf(',');
        if (punto < 0 && coma < 0) return Valor(texto, null, null);
        if (punto >= 0 && coma >= 0)
            return punto > coma ? Valor(texto, ',', '.') : Valor(texto, '.', ',');

        var separador = punto >= 0 ? '.' : ',';
        var veces = texto.Count(c => c == separador);
        var decimales = texto.Length - texto.LastIndexOf(separador) - 1;
        if (veces > 1) return Valor(texto, separador, null);            // 1.234.567
        if (decimales != 3) return Valor(texto, null, separador);       // 45000,5 / 2.50
        // "1.000" o "45,000": miles (lo normal en pesos) o una cantidad con 3 decimales.
        var miles = Valor(texto, separador, null);
        var conDecimales = Valor(texto, null, separador);
        return miles is null || conDecimales is null ? miles ?? conDecimales : new Numero([miles.Valores[0], conDecimales.Valores[0]]);
    }

    private static Numero? Valor(string texto, char? miles, char? decimales)
    {
        var limpio = miles is { } m ? texto.Replace(m.ToString(), "", StringComparison.Ordinal) : texto;
        if (decimales is { } d) limpio = limpio.Replace(d, '.');
        return decimal.TryParse(limpio, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var valor)
            ? new Numero([valor])
            : null;
    }

    /// <summary>Minúsculas y sin tildes, para buscar palabras clave ("Emisión" = "emision").</summary>
    private static string SinTildes(string texto)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    private static string Recortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..maximo];

    private static string Pesos(decimal valor) =>
        "$" + decimal.Round(valor, 0, MidpointRounding.AwayFromZero).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    [GeneratedRegex("^\\d[\\d.,]*\\d$|^\\d$")]
    private static partial Regex FormatoNumero();

    [GeneratedRegex("^\\$?\\d{1,3}([.,]\\d{3})+([.,]\\d{1,2})?$|^\\$?\\d+[.,]\\d{1,2}$")]
    private static partial Regex ConSeparadores();

    [GeneratedRegex("[a-z]+")]
    private static partial Regex Palabras();

    /// <summary>"factura electrónica de venta no. fev 1234", "fact. # 99", "factura: a-15".</summary>
    [GeneratedRegex(
        "\\bfact(?:ura|\\.)(?:\\s+(?:electronica|de|venta|cambiaria|original|no\\.?|nro\\.?|numero|n[°º]\\.?|#|:))*\\s*[:#.]?\\s*" +
        "(?!nit\\b|cc\\b|tel|cel)(?<num>[a-z]{1,6}[\\s-]?\\d{1,15}|\\d{1,15}(?:-\\d{1,10})?)\\b(?![.,/]\\d)")]
    private static partial Regex NumeroFactura();

    /// <summary>"número de factura: 1234", "no. factura fe-88".</summary>
    [GeneratedRegex("\\b(?:numero|no\\.?|nro\\.?)\\s*(?:de\\s+)?factura\\s*[:#.]?\\s*(?<num>[a-z]{1,6}[\\s-]?\\d{1,15}|\\d{1,15})\\b(?![.,/]\\d)")]
    private static partial Regex NumeroDeFactura();

    /// <summary>aaaa-mm-dd, dd/mm/aaaa (o mm/dd/aaaa) y "15 de diciembre de 2026" / "15-dic-2026".</summary>
    [GeneratedRegex(
        "\\b(?<y1>\\d{4})[/.-](?<m1>\\d{1,2})[/.-](?<d1>\\d{1,2})\\b" +
        "|\\b(?<d2>\\d{1,2})[/.-](?<m2>\\d{1,2})[/.-](?<y2>\\d{4})\\b" +
        "|\\b(?<d3>\\d{1,2})[\\s/.-]*(?:de\\s+)?(?<m3>ene|feb|mar|abr|may|jun|jul|ago|sep|set|oct|nov|dic)[a-z]*\\.?[\\s/.-]*(?:de\\s+|del\\s+)?(?<y3>\\d{4})\\b")]
    private static partial Regex Fechas();
}
