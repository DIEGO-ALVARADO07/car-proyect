import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { api } from './api';

/** Descarga un archivo de la API (Excel…) con la sesión del usuario y lo guarda con el nombre que envía el servidor. */
export async function descargar(http: HttpClient, ruta: string, params?: HttpParams, nombrePorDefecto = 'archivo.xlsx'): Promise<void> {
  const r = await firstValueFrom(http.get(api(ruta), { params, responseType: 'blob', observe: 'response' }));
  const disposicion = r.headers.get('Content-Disposition') ?? '';
  const nombre =
    /filename\*=UTF-8''([^;]+)/i.exec(disposicion)?.[1] ?? /filename="?([^";]+)"?/i.exec(disposicion)?.[1] ?? nombrePorDefecto;
  const url = URL.createObjectURL(r.body!);
  const enlace = document.createElement('a');
  enlace.href = url;
  enlace.download = decodeURIComponent(nombre);
  enlace.click();
  setTimeout(() => URL.revokeObjectURL(url), 10_000);
}
