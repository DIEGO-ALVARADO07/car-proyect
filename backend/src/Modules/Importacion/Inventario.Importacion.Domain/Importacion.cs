using System.Text.Json;
using Inventario.SharedKernel.Domain;

namespace Inventario.Importacion.Domain;

public enum EstadoImportacion
{
    /// <summary>Archivo leído y validado; el usuario revisa antes de confirmar (RF-IMP-03).</summary>
    VistaPrevia,
    /// <summary>Confirmada: un servicio guarda las filas en segundo plano; si algo lo interrumpe, continúa donde iba.</summary>
    Procesando,
    Procesada,
    Cancelada,
}

/// <summary>Cómo quedó cada fila en la vista previa.</summary>
public enum ResultadoFila
{
    /// <summary>Datos completos: el producto queda activo.</summary>
    Ok,
    /// <summary>Le faltan datos: el producto se crea pendiente (RF-IMP-04).</summary>
    Pendiente,
    /// <summary>La referencia ya existe (o se repite en el archivo): el usuario decide (RF-IMP-06).</summary>
    Duplicada,
    /// <summary>Sin referencia ni nombre: no se puede identificar el producto (RF-IMP-05).</summary>
    Error,
}

public enum AccionDuplicado
{
    /// <summary>No se toca el producto existente (por defecto).</summary>
    Omitir,
    /// <summary>Lo del Excel reemplaza lo existente; las celdas vacías no borran nada y el stock queda igual a la cantidad.</summary>
    Actualizar,
    /// <summary>Se crea otro producto con la referencia y un sufijo (-2, -3...).</summary>
    CrearNuevo,
}

/// <summary>Valor de una celda: el texto tal como se ve y, si la celda es numérica, el número exacto.</summary>
public sealed record Celda(string Texto, decimal? Numero = null);

/// <summary>Datos de la fila ya interpretados (lo que se guardará en el Catálogo).</summary>
public sealed record DatosFila
{
    public string? Referencia { get; init; }
    public bool ReferenciaGenerada { get; init; }
    public string? Nombre { get; init; }
    public string? Descripcion { get; init; }
    public string? Categoria { get; init; }
    public string? Subcategoria { get; init; }
    public string? Marca { get; init; }
    public string? UnidadMedida { get; init; }
    public decimal? Costo { get; init; }
    public decimal? PrecioVenta { get; init; }
    public decimal? Cantidad { get; init; }
    public decimal? StockMinimo { get; init; }
    public decimal? StockMaximo { get; init; }
    public string? Ubicacion { get; init; }
    public string? Proveedor { get; init; }
    public Guid? ProveedorId { get; init; }
    public string? ReferenciaProveedor { get; init; }
    public Dictionary<string, JsonElement> Atributos { get; init; } = [];

    /// <summary>Campos que le faltarán al producto (como Producto.Campos): si hay alguno, queda pendiente.</summary>
    public string[] CamposFaltantes { get; init; } = [];
}

/// <summary>
/// RF-IMP-02/03/09: un archivo Excel subido, con el resultado de cada fila. Nada toca el catálogo
/// ni el inventario hasta que se confirma.
/// </summary>
public sealed class ImportacionInventario : AggregateRoot, ITenantEntity, IAuditable
{
    /// <summary>
    /// D-44: días que una importación eliminada se puede reactivar. El borrado definitivo lo hace la función
    /// app_borrar_importaciones_eliminadas de la base, que tiene el mismo plazo escrito adentro.
    /// </summary>
    public const int DiasParaReactivar = 15;

    public const int MaxNombreArchivo = 200;
    public const int MaxIp = 45;

    private readonly List<FilaImportacion> _filas = [];

    public Guid TenantId { get; private set; }
    public Guid SucursalId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public string NombreArchivo { get; private set; } = null!;
    public EstadoImportacion Estado { get; private set; }
    public int TotalFilas { get; private set; }
    public int FilasOk { get; private set; }
    public int FilasPendientes { get; private set; }
    public int FilasDuplicadas { get; private set; }
    public int FilasError { get; private set; }
    public int ProductosCreados { get; private set; }
    public int ProductosActualizados { get; private set; }
    public int FilasOmitidas { get; private set; }
    public int FilasFallidas { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? ProcesadaEn { get; private set; }

    /// <summary>Quién confirmó y desde dónde: los productos, el kardex y la auditoría quedan a su nombre.</summary>
    public Guid? ConfirmadaPor { get; private set; }
    public string? ConfirmadaIp { get; private set; }

    /// <summary>RF-IMP-14: cuándo y quién la eliminó. Mientras tenga fecha, la empresa no la ve.</summary>
    public DateTimeOffset? EliminadaEn { get; private set; }
    public Guid? EliminadaPor { get; private set; }

    /// <summary>Claves de las columnas del archivo que se reconocieron.</summary>
    public string[] ColumnasReconocidas { get; private set; } = [];

    /// <summary>RF-IMP-07: proveedores escritos en el archivo que no existen (para ofrecer crearlos).</summary>
    public string[] ProveedoresNoEncontrados { get; private set; } = [];

    public IReadOnlyCollection<FilaImportacion> Filas => _filas.AsReadOnly();

    private ImportacionInventario() { }

    /// <summary>A la bitácora van confirmar, descartar, deshacer, eliminar y reactivar; no los contadores de la vista previa.</summary>
    bool IAuditable.DebeAuditar(CambioAuditado cambio, IReadOnlyCollection<string> propiedadesModificadas) =>
        cambio == CambioAuditado.Modificado
        && (propiedadesModificadas.Contains(nameof(Estado)) || propiedadesModificadas.Contains(nameof(EliminadaEn)));

    public static ImportacionInventario Crear(Guid tenantId, Guid sucursalId, Guid usuarioId, string nombreArchivo, DateTimeOffset ahora)
    {
        if (tenantId == Guid.Empty || sucursalId == Guid.Empty || usuarioId == Guid.Empty)
            throw new DomainException("La importación necesita empresa, sucursal y usuario.");

        var nombre = Texto.Obligatorio(Path.GetFileName(nombreArchivo ?? ""), 400, "El nombre del archivo");
        return new ImportacionInventario
        {
            TenantId = tenantId,
            SucursalId = sucursalId,
            UsuarioId = usuarioId,
            NombreArchivo = nombre.Length > MaxNombreArchivo ? nombre[..MaxNombreArchivo] : nombre,
            Estado = EstadoImportacion.VistaPrevia,
            CreadoEn = ahora,
        };
    }

    public void DefinirColumnas(IEnumerable<string> claves) => ColumnasReconocidas = [.. claves.Distinct(StringComparer.Ordinal)];

    public FilaImportacion AgregarFila(int numeroFila, Dictionary<string, Celda> celdas)
    {
        var fila = new FilaImportacion(this, numeroFila, celdas);
        _filas.Add(fila);
        return fila;
    }

    /// <summary>Recalcula los contadores de la vista previa.</summary>
    public void Contar()
    {
        TotalFilas = _filas.Count;
        FilasOk = _filas.Count(f => f.Resultado == ResultadoFila.Ok);
        FilasPendientes = _filas.Count(f => f.Resultado == ResultadoFila.Pendiente);
        FilasDuplicadas = _filas.Count(f => f.Resultado == ResultadoFila.Duplicada);
        FilasError = _filas.Count(f => f.Resultado == ResultadoFila.Error);
        ProveedoresNoEncontrados = [.. _filas
            .Where(f => f.Datos.Proveedor is not null && f.Datos.ProveedorId is null)
            .Select(f => f.Datos.Proveedor!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    public void ValidarEditable()
    {
        if (Estado != EstadoImportacion.VistaPrevia)
            throw new DomainException("La importación ya fue confirmada o cancelada; no se puede cambiar.");
    }

    /// <summary>Deja la importación lista para guardarse en segundo plano. Confirmar otra vez mientras se guarda no cambia nada.</summary>
    public void Confirmar(Guid usuarioId, string? ip)
    {
        if (Estado is EstadoImportacion.Procesada or EstadoImportacion.Cancelada)
            throw new DomainException("La importación ya fue procesada o cancelada.");
        if (Estado == EstadoImportacion.Procesando) return;

        Estado = EstadoImportacion.Procesando;
        ConfirmadaPor = usuarioId;
        ConfirmadaIp = ip is { Length: > MaxIp } ? ip[..MaxIp] : ip;
    }

    /// <summary>RF-IMP-09: deja el resumen final.</summary>
    public void Terminar(int creados, int actualizados, int omitidos, int fallidos, DateTimeOffset ahora)
    {
        ProductosCreados = creados;
        ProductosActualizados = actualizados;
        FilasOmitidas = omitidos;
        FilasFallidas = fallidos;
        Estado = EstadoImportacion.Procesada;
        ProcesadaEn = ahora;
    }

    public void Cancelar()
    {
        ValidarEditable();
        Estado = EstadoImportacion.Cancelada;
    }

    public void ValidarDeshacer()
    {
        if (Estado != EstadoImportacion.Procesada)
            throw new DomainException("Solo se puede deshacer una importación que ya se guardó.");
    }

    /// <summary>
    /// RF-IMP-15: después de retirar del catálogo los productos sin uso, el archivo vuelve a la vista previa con
    /// todas sus filas. Las de productos que se conservaron quedan marcadas y no se importan otra vez.
    /// </summary>
    public void Deshacer()
    {
        ValidarDeshacer();
        foreach (var fila in _filas) fila.Deshacer();
        Estado = EstadoImportacion.VistaPrevia;
        ProductosCreados = ProductosActualizados = FilasOmitidas = FilasFallidas = 0;
        ProcesadaEn = null;
        ConfirmadaPor = null;
        ConfirmadaIp = null;
    }

    /// <summary>RF-IMP-14: la empresa deja de verla. Los productos que creó los borra el caso de uso, que guarda su copia.</summary>
    public void Eliminar(Guid usuarioId, DateTimeOffset ahora)
    {
        if (Estado == EstadoImportacion.Procesando)
            throw new DomainException("La importación se está guardando. Espere a que termine para eliminarla.");
        if (EliminadaEn is not null) return;
        EliminadaEn = ahora;
        EliminadaPor = usuarioId;
    }

    /// <summary>RF-PLT-18: el Super Admin se la devuelve a la empresa con sus productos.</summary>
    /// <param name="sinRestaurar">Productos que no volvieron porque otro ya usa su referencia.</param>
    public void Reactivar(int sinRestaurar)
    {
        EliminadaEn = null;
        EliminadaPor = null;
        ProductosCreados -= sinRestaurar;
        FilasOmitidas += sinRestaurar;
    }
}

/// <summary>Una fila del Excel. Ninguna se descarta: hasta las de error quedan para el reporte.</summary>
public sealed class FilaImportacion : Entity, ITenantEntity
{
    public const int MaxObservacion = 300;
    private const string SeConservo = "Su producto se conservó al deshacer la importación porque ya está en uso: no se importa otra vez.";

    public Guid TenantId { get; private set; }
    public Guid ImportacionId { get; private set; }
    public int NumeroFila { get; private set; }

    /// <summary>Celdas tal como venían, por clave de columna (para revalidar y para el reporte).</summary>
    public Dictionary<string, Celda> Celdas { get; private set; } = [];

    public DatosFila Datos { get; private set; } = new();
    public ResultadoFila Resultado { get; private set; }
    public List<string> Observaciones { get; private set; } = [];
    public AccionDuplicado? AccionDuplicado { get; private set; }
    public Guid? ProductoExistenteId { get; private set; }

    // Resultado del proceso (al confirmar).
    public bool Procesada { get; private set; }
    public Guid? ProductoId { get; private set; }
    public string? EstadoProducto { get; private set; }
    public string? ErrorProceso { get; private set; }

    private FilaImportacion() { }

    internal FilaImportacion(ImportacionInventario importacion, int numeroFila, Dictionary<string, Celda> celdas)
    {
        TenantId = importacion.TenantId;
        ImportacionId = importacion.Id;
        NumeroFila = numeroFila;
        Celdas = celdas;
    }

    /// <summary>Resultado de validar la fila. Una duplicada conserva la acción que ya había elegido el usuario.</summary>
    public void Clasificar(DatosFila datos, ResultadoFila resultado, IEnumerable<string> observaciones, Guid? productoExistenteId)
    {
        ArgumentNullException.ThrowIfNull(datos);
        Datos = datos;
        Resultado = resultado;
        Observaciones = [.. observaciones.Select(o => o.Length > MaxObservacion ? o[..MaxObservacion] : o)];
        ProductoExistenteId = productoExistenteId;
        AccionDuplicado = resultado == ResultadoFila.Duplicada
            ? AccionDuplicado ?? Domain.AccionDuplicado.Omitir
            : null;
    }

    public void ElegirAccion(AccionDuplicado accion)
    {
        if (Resultado != ResultadoFila.Duplicada) throw new DomainException($"La fila {NumeroFila} no es duplicada.");
        if (Procesada) throw new DomainException($"El producto de la fila {NumeroFila} ya está en el catálogo.");
        AccionDuplicado = accion;
    }

    /// <summary>true si al confirmar hay que guardar algo de esta fila.</summary>
    public bool SeProcesa => !Procesada && Resultado != ResultadoFila.Error && AccionDuplicado != Domain.AccionDuplicado.Omitir;

    public void MarcarProcesada(Guid? productoId, string? estadoProducto)
    {
        Procesada = true;
        ProductoId = productoId;
        EstadoProducto = estadoProducto;
        ErrorProceso = null;
    }

    /// <summary>
    /// Vuelve a quedar por importar, salvo que su producto se haya conservado (sigue teniendo ProductoId). La que
    /// actualizó un producto que ya existía vuelve a "no importar": repetirla le cambiaría el stock de hoy.
    /// </summary>
    internal void Deshacer()
    {
        var actualizo = AccionDuplicado == Domain.AccionDuplicado.Actualizar;
        if (actualizo) AccionDuplicado = Domain.AccionDuplicado.Omitir;
        if (Procesada && ProductoId is not null && !actualizo)
        {
            Resultado = ResultadoFila.Duplicada;
            AccionDuplicado = Domain.AccionDuplicado.Omitir;
            Observaciones = [SeConservo];
            return;
        }
        Procesada = false;
        ProductoId = null;
        EstadoProducto = null;
        ErrorProceso = null;
    }

    public void MarcarFallida(string error)
    {
        ErrorProceso = string.IsNullOrWhiteSpace(error) ? "Error desconocido."
            : error.Length > MaxObservacion ? error[..MaxObservacion] : error;
    }
}
