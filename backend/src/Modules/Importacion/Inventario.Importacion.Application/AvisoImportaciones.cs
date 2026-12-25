using System.Threading.Channels;

namespace Inventario.Importacion.Application;

/// <summary>
/// Despierta al servicio que guarda las importaciones apenas alguien confirma una. Es solo para no
/// esperar la siguiente revisión: la cola de verdad son las importaciones en estado "procesando" de
/// la base de datos, así que un aviso perdido (otra instancia, un reinicio) no pierde nada.
/// </summary>
public sealed class AvisoImportaciones
{
    private readonly Channel<bool> _canal = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Avisar() => _canal.Writer.TryWrite(true);

    /// <summary>Termina con el primer aviso o al cumplirse el plazo.</summary>
    public async Task EsperarAsync(TimeSpan maximo, CancellationToken ct)
    {
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        plazo.CancelAfter(maximo);
        try { await _canal.Reader.ReadAsync(plazo.Token); }
        catch (OperationCanceledException) { /* se cumplió el plazo o se apaga el servidor */ }
    }
}
