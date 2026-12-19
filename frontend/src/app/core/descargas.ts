import { HttpClient, HttpParams } from '@angular/common/http';
import { firstValueFrom } from 'rxjs';
import { api } from './api';

/** Descarga un archivo de la API (Excel…) con la sesión del usuario y lo guarda con el nombre que envía el servidor. */
export async function descargar(
  http: HttpClient,
  ruta: string,
  params?: HttpParams,
  nombrePorDefecto = 'archivo.xlsx',
  /** Con cuerpo se pide por POST (por ejemplo, una selección). */
  cuerpo?: unknown,
): Promise<void> {
  const opciones = { params, responseType: 'blob' as const, observe: 'response' as const };
  const r = await firstValueFrom(cuerpo === undefined ? http.get(api(ruta), opciones) : http.post(api(ruta), cuerpo, opciones));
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
