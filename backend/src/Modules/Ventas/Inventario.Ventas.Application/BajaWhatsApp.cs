using Inventario.SharedKernel.Application;
using Inventario.SharedKernel.Domain;
using Microsoft.EntityFrameworkCore;

namespace Inventario.Ventas.Application;

/// <summary>
/// RF-CAR-31: el cliente respondió "NO" o "BAJA" al WhatsApp. El número remitente es el mismo para
/// todas las empresas, así que se le quita la autorización de WhatsApp en todas las que lo tienen con
/// ese número (Ley 2300: el cliente decide por qué canal lo contactan).
/// </summary>
public sealed class BajaWhatsApp(IVentasDbContext db, ITenantContext tenant, TimeProvider clock) : IBajaWhatsApp
{
    public async Task<int> DarDeBajaAsync(string numeroE164, CancellationToken ct)
    {
        if (Telefonos.E164(numeroE164) is not { } numero) return 0;
        var ultimos = numero[^4..];

        using var sistema = tenant.ElevarAccesoSistema();
        var candidatos = await db.Clientes
            .Where(c => c.AutorizaWhatsapp && c.Whatsapp != null && c.Whatsapp.EndsWith(ultimos))
            .ToListAsync(ct);
        var clientes = candidatos.Where(c => Telefonos.E164(c.Whatsapp) == numero).ToList();
        var ahora = clock.GetUtcNow();
        foreach (var cliente in clientes) cliente.RevocarWhatsapp(ahora);
        await db.SaveChangesAsync(ct);
        return clientes.Count;
    }
}
