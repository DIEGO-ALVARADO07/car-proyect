using Inventario.Cartera.Domain;
using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Cartera.Application;

/// <summary>
/// RF-CAR-12: CREDITO_VENCIDO al responsable del crédito cuando una cuota pasa su fecha sin pagarse
/// (una vez por cuota), para que haga el seguimiento de cobro.
/// </summary>
public sealed class AvisosDeCartera(ICarteraDbContext db, INotificador notificador) : ITareaProgramada
{
    public string Nombre => "cartera.creditos_vencidos";

    public async Task EjecutarAsync(DateOnly hoy, CancellationToken ct)
    {
        var creditos = await db.Creditos.AsNoTracking().Include(c => c.Cuotas)
            .Where(c => c.Estado == EstadoCredito.AlDia && c.Cuotas.Any(q => q.FechaVencimiento < hoy && q.Estado != EstadoCuota.Pagada))
            .ToListAsync(ct);
        if (creditos.Count == 0) return;

        var clientes = creditos.Select(c => c.ClienteId).Distinct().ToList();
        var nombres = await db.Clientes.Where(c => clientes.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nombre, ct);
        foreach (var credito in creditos)
        {
            var cuota = credito.Cuotas.Where(q => q.EstaVencidaEn(hoy)).OrderBy(q => q.Numero).FirstOrDefault();
            if (cuota is null) continue;
            await notificador.NotificarAsync(new Aviso(EventosNotificacion.CreditoVencido, "Crédito vencido",
                $"{nombres.GetValueOrDefault(credito.ClienteId) ?? "Cliente"}: la cuota {cuota.Numero} de {Formato.Pesos(cuota.Pendiente)} "
                + $"venció el {Formato.Fecha(cuota.FechaVencimiento)}. Saldo del crédito: {Formato.Pesos(credito.Saldo)}.")
            {
                EntidadTipo = "credito", EntidadId = credito.Id, UsuarioDestino = credito.ResponsableId,
                Clave = $"credito:{credito.Id:N}:cuota:{cuota.Numero}",
            }, ct);
        }
    }
}
