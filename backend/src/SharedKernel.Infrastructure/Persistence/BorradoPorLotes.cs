using Inventario.SharedKernel.Application;
using Microsoft.EntityFrameworkCore;

namespace Inventario.SharedKernel.Infrastructure.Persistence;

/// <summary>
/// D-40: base de las tareas que borran registros viejos. La API no tiene permiso para borrarlos: llama una
/// función de la base que tiene el plazo escrito adentro. Va por lotes, cada uno en su transacción, para no
/// tener las tablas ocupadas.
/// </summary>
public abstract class BorradoPorLotes(DbContext db) : ITareaMantenimiento
{
    private const int Lote = 2_000;

    public abstract string Nombre { get; }

    /// <summary>Consulta que borra hasta <paramref name="maximo"/> registros y devuelve cuántos borró en "Value".</summary>
    protected abstract FormattableString Consulta(int maximo);

    public async Task<int> EjecutarAsync(CancellationToken ct)
    {
        var total = 0;
        int borrados;
        do
        {
            borrados = (await db.Database.SqlQuery<int>(Consulta(Lote)).ToListAsync(ct))[0];
            total += borrados;
        }
        while (borrados > 0);
        return total;
    }
}
