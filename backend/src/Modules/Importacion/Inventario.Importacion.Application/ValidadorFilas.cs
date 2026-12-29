using System.Globalization;
using System.Text.Json;
using Inventario.Catalogo.Application;
using Inventario.Catalogo.Domain;
using Inventario.Importacion.Domain;
using Inventario.SharedKernel.Domain;

namespace Inventario.Importacion.Application;

/// <summary>
/// RF-IMP-03 a 07: interpreta y clasifica cada fila (ok, pendiente, duplicada o error) sin guardar
/// nada en el catálogo. Se usa al subir el archivo y al revalidar (por ejemplo, después de crear
/// los proveedores que faltaban).
/// </summary>
public sealed class ValidadorFilas(ImportacionCatalogo catalogo)
{
    public async Task ValidarAsync(ImportacionInventario importacion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(importacion);
        var esquema = (await catalogo.PlantillaAsync(ct))?.Atributos ?? [];
        var proveedores = await catalogo.ProveedoresAsync(ct);
        var (categorias, marcas) = await catalogo.NombresExistentesAsync(ct);

        var filas = importacion.Filas.OrderBy(f => f.NumeroFila).ToList();
        var referencias = filas.Select(f => ReferenciaDe(f)).OfType<string>().ToList();
        var existentes = await catalogo.ProductosPorReferenciaAsync(referencias, ct);
        var inactivos = await catalogo.InactivosAsync(existentes.Values, ct);
        var primeraFila = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var fila in filas)
        {
            if (fila.Procesada) continue; // su producto se conservó al deshacer la importación: no se vuelve a importar
            var obs = new List<string>();
            var datos = Interpretar(fila, esquema, proveedores, categorias, marcas, obs);

            if (datos.Referencia is null && datos.Nombre is null)
            {
                obs.Insert(0, "Sin referencia ni nombre: no se puede identificar el producto.");
                fila.Clasificar(datos, ResultadoFila.Error, obs, null);
                continue;
            }
            if (datos.Referencia is null)
            {
                obs.Insert(0, "La referencia no es válida.");
                fila.Clasificar(datos, ResultadoFila.Error, obs, null);
                continue;
            }

            existentes.TryGetValue(datos.Referencia, out var existenteId);
            Guid? existente = existenteId == Guid.Empty ? null : existenteId;
            if (primeraFila.TryGetValue(datos.Referencia, out var anterior))
            {
                obs.Insert(0, $"Repite la referencia de la fila {anterior}.");
                fila.Clasificar(datos, ResultadoFila.Duplicada, obs, existente);
                continue;
            }
            primeraFila[datos.Referencia] = fila.NumeroFila;

            if (existente is not null)
            {
                obs.Insert(0, inactivos.Contains(existente.Value)
                    ? "Ya existe un producto con esta referencia y está inactivo: si lo actualiza, vuelve a quedar activo."
                    : "Ya existe un producto con esta referencia.");
                fila.Clasificar(datos, ResultadoFila.Duplicada, obs, existente);
                continue;
            }

            fila.Clasificar(datos, datos.CamposFaltantes.Length == 0 ? ResultadoFila.Ok : ResultadoFila.Pendiente, obs, null);
        }

        importacion.Contar();
    }

    /// <summary>Referencia normalizada de la fila, o la provisional que ya se le había generado.</summary>
    private static string? ReferenciaDe(FilaImportacion fila)
    {
        if (fila.Datos.ReferenciaGenerada) return fila.Datos.Referencia;
        var texto = Texto(fila, Columnas.Referencia);
        if (texto is null) return null;
        try { return Producto.NormalizarReferencia(texto); }
        catch (DomainException) { return null; }
    }

    private static DatosFila Interpretar(
        FilaImportacion fila, IReadOnlyList<DefinicionAtributo> esquema, Dictionary<string, ProveedorEncontrado> proveedores,
        HashSet<string> categorias, HashSet<string> marcas, List<string> obs)
    {
        var nombre = Recortar(Texto(fila, Columnas.Nombre), Producto.MaxNombre, "El nombre", obs);

        // Referencia: obligatoria y única. Sin ella pero con nombre, se genera una provisional.
        string? referencia = null;
        var generada = false;
        var textoReferencia = Texto(fila, Columnas.Referencia);
        if (textoReferencia is not null)
        {
            if (textoReferencia.Length > Producto.MaxReferencia)
                obs.Add($"La referencia supera {Producto.MaxReferencia} caracteres.");
            else
                referencia = Producto.NormalizarReferencia(textoReferencia);
        }
        else if (nombre is not null)
        {
            referencia = fila.Datos.ReferenciaGenerada ? fila.Datos.Referencia
                : "SINREF-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
            generada = true;
            obs.Add($"No trae referencia: se usará {referencia} (se puede cambiar después).");
        }

        var categoria = Recortar(Texto(fila, Columnas.Categoria), Categoria.MaxNombre, "La categoría", obs);
        var subcategoria = Recortar(Texto(fila, Columnas.Subcategoria), Categoria.MaxNombre, "La subcategoría", obs);
        if (subcategoria is not null && categoria is null)
        {
            obs.Add("Trae subcategoría sin categoría: se ignora la subcategoría.");
            subcategoria = null;
        }
        if (categoria is not null && !categorias.Contains(SharedKernel.Domain.Texto.Clave(categoria)))
            obs.Add($"Se creará la categoría '{categoria}'.");

        var marca = Recortar(Texto(fila, Columnas.Marca), Marca.MaxNombre, "La marca", obs);
        if (marca is not null && !marcas.Contains(SharedKernel.Domain.Texto.Clave(marca)))
            obs.Add($"Se creará la marca '{marca}'.");

        var unidad = Recortar(Texto(fila, Columnas.Unidad), Producto.MaxUnidad, "La unidad", obs)?.ToUpperInvariant();

        var precio = Dinero(fila, Columnas.PrecioVenta, "El precio de venta", mayorQueCero: true, obs);
        var costo = Dinero(fila, Columnas.Costo, "El costo", mayorQueCero: false, obs);
        var cantidad = Cantidad(fila, Columnas.Cantidad, "La cantidad", obs, "no se cargará stock");
        var minimo = Cantidad(fila, Columnas.StockMinimo, "El stock mínimo", obs, "se deja en 0");
        var maximo = Cantidad(fila, Columnas.StockMaximo, "El stock máximo", obs, "se deja vacío");
        if (maximo is not null && maximo < (minimo ?? 0))
        {
            obs.Add("El stock máximo es menor que el mínimo: se deja vacío.");
            maximo = null;
        }

        // RF-IMP-07: el proveedor se reconoce por código/alias o por nombre.
        var textoProveedor = Texto(fila, Columnas.Proveedor);
        Guid? proveedorId = null;
        if (textoProveedor is not null)
        {
            if (!proveedores.TryGetValue(SharedKernel.Domain.Texto.Clave(textoProveedor), out var proveedor))
                obs.Add($"El proveedor '{textoProveedor}' no existe: créelo y revalide, o el producto quedará pendiente.");
            else if (!proveedor.Activo)
                obs.Add($"El proveedor '{proveedor.Nombre}' está inactivo: el producto quedará pendiente.");
            else
                proveedorId = proveedor.Id;
        }

        var faltantes = new List<string>(5);
        if (nombre is null) faltantes.Add(Producto.Campos.Nombre);
        if (precio is null) faltantes.Add(Producto.Campos.PrecioVenta);
        if (costo is null) faltantes.Add(Producto.Campos.Costo);
        if (categoria is null) faltantes.Add(Producto.Campos.Categoria);
        if (proveedorId is null) faltantes.Add(Producto.Campos.Proveedor);

        return new DatosFila
        {
            Referencia = referencia,
            ReferenciaGenerada = generada,
            Nombre = nombre,
            Descripcion = Recortar(Texto(fila, Columnas.Descripcion), Producto.MaxDescripcion, "La descripción", obs),
            Categoria = categoria,
            Subcategoria = subcategoria,
            Marca = marca,
            UnidadMedida = unidad,
            Costo = costo,
            PrecioVenta = precio,
            Cantidad = cantidad,
            StockMinimo = minimo,
            StockMaximo = maximo,
            Ubicacion = Recortar(Texto(fila, Columnas.Ubicacion), Producto.MaxUbicacion, "La ubicación", obs),
            Proveedor = textoProveedor,
            ProveedorId = proveedorId,
            ReferenciaProveedor = Recortar(Texto(fila, Columnas.ReferenciaProveedor), ProductoProveedor.MaxReferencia,
                "La referencia del proveedor", obs),
            Atributos = Atributos(fila, esquema, obs),
            CamposFaltantes = [.. faltantes],
        };
    }

    private static Dictionary<string, JsonElement> Atributos(FilaImportacion fila, IReadOnlyList<DefinicionAtributo> esquema, List<string> obs)
    {
        var resultado = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var definicion in esquema)
        {
            if (!fila.Celdas.TryGetValue(Columnas.PrefijoAtributo + definicion.Clave, out var celda) ||
                string.IsNullOrWhiteSpace(celda.Texto)) continue;

            var valor = definicion.Tipo == TipoAtributo.Numero && Columnas.Numero(celda) is { } numero
                ? JsonSerializer.SerializeToElement(numero)
                : JsonSerializer.SerializeToElement(celda.Texto.Trim());
            try
            {
                foreach (var (clave, normal) in AtributosProducto.Normalizar(esquema, new Dictionary<string, JsonElement> { [definicion.Clave] = valor }))
                    resultado[clave] = normal;
            }
            catch (DomainException ex)
            {
                obs.Add($"{ex.Message} Se ignora '{celda.Texto.Trim()}'.");
            }
        }
        return resultado;
    }

    private static string? Texto(FilaImportacion fila, string clave) =>
        fila.Celdas.TryGetValue(clave, out var celda) && !string.IsNullOrWhiteSpace(celda.Texto) ? celda.Texto.Trim() : null;

    private static string? Recortar(string? valor, int maximo, string campo, List<string> obs)
    {
        if (valor is null || valor.Length <= maximo) return valor;
        obs.Add($"{campo} supera {maximo} caracteres: se recortó.");
        return valor[..maximo].TrimEnd();
    }

    private static decimal? Dinero(FilaImportacion fila, string clave, string campo, bool mayorQueCero, List<string> obs)
    {
        if (!fila.Celdas.TryGetValue(clave, out var celda) || string.IsNullOrWhiteSpace(celda.Texto)) return null;
        var valor = Columnas.Numero(celda);
        if (valor is null || valor < 0 || (mayorQueCero && valor == 0))
        {
            obs.Add($"{campo} '{celda.Texto.Trim()}' no es un valor válido: queda vacío.");
            return null;
        }
        return decimal.Round(valor.Value, 2, MidpointRounding.AwayFromZero);
    }

    private static decimal? Cantidad(FilaImportacion fila, string clave, string campo, List<string> obs, string consecuencia)
    {
        if (!fila.Celdas.TryGetValue(clave, out var celda) || string.IsNullOrWhiteSpace(celda.Texto)) return null;
        var valor = Columnas.Numero(celda);
        if (valor is null || valor < 0)
        {
            obs.Add($"{campo} '{celda.Texto.Trim()}' no es un número válido: {consecuencia}.");
            return null;
        }
        return decimal.Round(valor.Value, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>Texto para mostrar un número en el reporte.</summary>
    internal static string Mostrar(decimal? valor) => valor?.ToString("0.###", CultureInfo.InvariantCulture) ?? "";
}
