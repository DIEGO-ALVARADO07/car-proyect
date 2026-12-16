using System.Text.RegularExpressions;
using Inventario.SharedKernel.Application;

namespace Inventario.SharedKernel.Infrastructure.Archivos;

/// <summary>
/// Almacén en una carpeta del servidor (Almacenamiento:Ruta). En producción la carpeta debe ser
/// un volumen persistente con copia de seguridad; cambiarlo por un almacén de objetos (S3, Azure
/// Blob) solo requiere otra implementación de <see cref="IAlmacenArchivos"/>.
/// Estructura: {empresa}/{carpeta}/{id}{extensión}.
/// </summary>
public sealed partial class AlmacenArchivosLocal : IAlmacenArchivos
{
    private readonly string _raiz;

    public AlmacenArchivosLocal(string raiz)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(raiz);
        _raiz = Path.GetFullPath(raiz);
    }

    public string NuevaClave(Guid tenantId, string carpeta, string extension)
    {
        var clave = $"{tenantId:N}/{carpeta}/{Guid.CreateVersion7():N}{extension}";
        return EsClaveValida(clave) ? clave : throw new ArgumentException($"Carpeta o extensión no válida: '{carpeta}', '{extension}'.");
    }

    public async Task GuardarAsync(string clave, byte[] contenido, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        var ruta = Ruta(clave);
        Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
        // FileMode.CreateNew: una clave nunca se sobrescribe.
        await using var archivo = new FileStream(ruta, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await archivo.WriteAsync(contenido, ct);
    }

    public async Task<byte[]?> LeerAsync(string clave, CancellationToken ct)
    {
        var ruta = Ruta(clave);
        return File.Exists(ruta) ? await File.ReadAllBytesAsync(ruta, ct) : null;
    }

    public Task EliminarAsync(string clave, CancellationToken ct)
    {
        var ruta = Ruta(clave);
        if (File.Exists(ruta)) File.Delete(ruta);
        return Task.CompletedTask;
    }

    /// <summary>Solo claves armadas por <see cref="NuevaClave"/>: nada de "..", rutas absolutas ni otros caracteres.</summary>
    private string Ruta(string clave)
    {
        if (!EsClaveValida(clave)) throw new ArgumentException("Clave de archivo no válida.", nameof(clave));
        return Path.Combine(_raiz, clave.Replace('/', Path.DirectorySeparatorChar));
    }

    private static bool EsClaveValida(string clave) => FormatoClave().IsMatch(clave);

    [GeneratedRegex("^[0-9a-f]{32}/[a-z0-9][a-z0-9-]{0,40}/[0-9a-f]{32}\\.[a-z0-9]{1,5}$")]
    private static partial Regex FormatoClave();
}
