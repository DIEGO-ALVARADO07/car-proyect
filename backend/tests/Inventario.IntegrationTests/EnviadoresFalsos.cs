using System.Collections.Concurrent;
using Inventario.Notificaciones.Application;

namespace Inventario.IntegrationTests;

/// <summary>Push y WhatsApp de mentira: guardan lo enviado. Un destino que empieza por "falla" da error temporal.</summary>
public sealed class EnviadoresFalsos : IEnviadorPush, IEnviadorWhatsApp
{
    public sealed record Enviado(string Canal, string Destino, MensajeSaliente Mensaje);

    public ConcurrentQueue<Enviado> Enviados { get; } = new();

    public bool Configurado => true;

    public bool TienePlantilla(string evento) => true;

    Task<ResultadoEnvio> IEnviadorPush.EnviarAsync(string token, MensajeSaliente mensaje, CancellationToken ct) =>
        Task.FromResult(Registrar("push", token, mensaje));

    Task<ResultadoEnvio> IEnviadorWhatsApp.EnviarAsync(string numero, MensajeSaliente mensaje, CancellationToken ct) =>
        Task.FromResult(Registrar("whatsapp", numero, mensaje));

    public IReadOnlyList<Enviado> A(string destino) => Enviados.Where(e => e.Destino == destino).ToList();

    private ResultadoEnvio Registrar(string canal, string destino, MensajeSaliente mensaje)
    {
        if (destino.StartsWith("falla", StringComparison.Ordinal)) return ResultadoEnvio.Temporal("Error simulado");
        Enviados.Enqueue(new Enviado(canal, destino, mensaje));
        return ResultadoEnvio.Ok($"SM{Guid.NewGuid():N}", canal == "whatsapp" ? 0.01m : null);
    }
}
