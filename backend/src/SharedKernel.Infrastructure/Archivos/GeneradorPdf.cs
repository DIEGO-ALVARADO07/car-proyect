using System.Globalization;
using System.Text;
using Inventario.SharedKernel.Application;

namespace Inventario.SharedKernel.Infrastructure.Archivos;

/// <summary>
/// RF-VEN-10: PDF en tamaño carta. Si las filas no caben, sigue en otra página y repite los títulos de la tabla.
/// </summary>
/// <remarks>
/// Escribe el archivo directamente, sin librería: solo necesita texto y líneas con Helvetica, que trae todo lector
/// de PDF, así que pesa pocos KB. PdfPig, que se usa para leer facturas, no sabe escribir tildes ni eñes con esas
/// letras, y las demás opciones piden una licencia o incluir el archivo de una letra. Las pruebas lo abren con PdfPig.
/// </remarks>
public sealed class GeneradorPdf : IGeneradorPdf
{
    public byte[] Documento(DocumentoPdf documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var hoja = new Hoja();

        for (var i = 0; i < documento.Negocio.Count; i++) hoja.Parrafo(documento.Negocio[i], i == 0 ? 14 : 10, negrita: i == 0);
        hoja.Espacio(6);
        hoja.Parrafo(documento.Titulo, 12, negrita: true);
        hoja.Espacio(4);
        foreach (var (dato, valor) in documento.Datos) hoja.Dato(dato, valor);
        foreach (var aviso in documento.Avisos)
        {
            hoja.Espacio(4);
            hoja.Parrafo(aviso, 10, negrita: true);
        }

        hoja.Espacio(8);
        hoja.Tabla(documento.Columnas, documento.Filas);
        hoja.Espacio(6);
        for (var i = 0; i < documento.Totales.Count; i++)
            hoja.Total(documento.Totales[i].Dato, documento.Totales[i].Valor, negrita: i == documento.Totales.Count - 1);
        hoja.Espacio(10);
        foreach (var nota in documento.Notas) hoja.Parrafo(nota, 9);
        return hoja.Cerrar();
    }

    /// <summary>Lleva la cuenta de por dónde va la página: escribe hacia abajo y abre otra cuando no cabe.</summary>
    private sealed class Hoja
    {
        private const double Margen = 48;
        private const double Interlinea = 1.35;
        private const double AnchoCarta = 612, AltoCarta = 792;
        private const double Derecha = AnchoCarta - Margen;
        private const double Ancho = Derecha - Margen;

        /// <summary>Lo que se dibuja en cada página, en el lenguaje de los PDF.</summary>
        private readonly List<StringBuilder> _paginas = [];
        private double _y;

        public Hoja() => Nueva();

        public void Espacio(double puntos) => _y -= puntos;

        public void Parrafo(string texto, double tamano, bool negrita = false)
        {
            foreach (var renglon in Partir(texto, tamano, negrita, Ancho))
            {
                Bajar(tamano);
                Escribir(renglon, tamano, Margen, negrita);
            }
        }

        public void Dato(string dato, string valor)
        {
            const double tamano = 10, columna = 95;
            var primero = true;
            foreach (var renglon in Partir(valor, tamano, negrita: false, Ancho - columna))
            {
                Bajar(tamano);
                if (primero) Escribir(dato + ":", tamano, Margen, negrita: true);
                Escribir(renglon, tamano, Margen + columna);
                primero = false;
            }
        }

        public void Total(string dato, string valor, bool negrita)
        {
            var tamano = negrita ? 12 : 10;
            Bajar(tamano);
            ALaDerecha(dato, tamano, Derecha - 110, negrita);
            ALaDerecha(valor, tamano, Derecha, negrita);
        }

        public void Tabla(IReadOnlyList<ColumnaPdf> columnas, IReadOnlyList<IReadOnlyList<string>> filas)
        {
            const double tamano = 9, separacion = 8;
            var pesos = columnas.Sum(c => c.Peso);
            var anchos = columnas.Select(c => c.Peso / pesos * Ancho).ToArray();
            Titulos();
            foreach (var fila in filas)
            {
                var celdas = fila.Select((texto, c) => Partir(texto, tamano, negrita: false, anchos[c] - separacion)).ToArray();
                var renglones = celdas.Max(c => c.Count);
                // La fila entera va en la misma página, con sus títulos.
                if (_y - renglones * tamano * Interlinea - 6 < Margen)
                {
                    Nueva();
                    Titulos();
                }
                for (var r = 0; r < renglones; r++)
                {
                    Bajar(tamano);
                    Renglon(celdas.Select(c => r < c.Count ? c[r] : ""), negrita: false);
                }
                Linea(3);
            }

            void Titulos()
            {
                Bajar(tamano);
                Renglon(columnas.Select(c => c.Titulo), negrita: true);
                Linea(4);
            }

            void Renglon(IEnumerable<string> textos, bool negrita)
            {
                var x = Margen;
                foreach (var (texto, c) in textos.Select((t, i) => (t, i)))
                {
                    if (columnas[c].Numero) ALaDerecha(texto, tamano, x + anchos[c], negrita);
                    else Escribir(texto, tamano, x, negrita);
                    x += anchos[c];
                }
            }
        }

        /// <summary>Arma el archivo: catálogo, páginas, las dos letras y el índice de posiciones que pide el formato.</summary>
        public byte[] Cerrar()
        {
            const int primeraPagina = 5;
            List<string> objetos =
            [
                "<< /Type /Catalog /Pages 2 0 R /Lang (es-CO) >>",
                $"<< /Type /Pages /Count {_paginas.Count} /Kids [{string.Join(' ', _paginas.Select((_, i) => $"{primeraPagina + 2 * i} 0 R"))}] >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>",
            ];
            foreach (var (pagina, i) in _paginas.Select((p, i) => (p, i)))
            {
                objetos.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Num(AnchoCarta)} {Num(AltoCarta)}] /Contents {primeraPagina + 2 * i + 1} 0 R "
                    + "/Resources << /Font << /N 3 0 R /B 4 0 R >> >> >>");
                objetos.Add($"<< /Length {pagina.Length} >>\nstream\n{pagina}\nendstream");
            }

            // Latin1 usa un byte por letra: la posición en el texto es la posición en el archivo.
            var archivo = new StringBuilder("%PDF-1.4\n%âãÏÓ\n");
            var posiciones = new List<int>();
            for (var i = 0; i < objetos.Count; i++)
            {
                posiciones.Add(archivo.Length);
                archivo.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objetos[i]}\nendobj\n");
            }
            var indice = archivo.Length;
            archivo.Append(CultureInfo.InvariantCulture, $"xref\n0 {objetos.Count + 1}\n0000000000 65535 f \n");
            foreach (var posicion in posiciones) archivo.Append(CultureInfo.InvariantCulture, $"{posicion:0000000000} 00000 n \n");
            archivo.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objetos.Count + 1} /Root 1 0 R >>\nstartxref\n{indice}\n%%EOF\n");
            return Encoding.Latin1.GetBytes(archivo.ToString());
        }

        private void Nueva()
        {
            _paginas.Add(new StringBuilder());
            _y = AltoCarta - Margen;
        }

        private void Bajar(double tamano)
        {
            if (_y - tamano * Interlinea < Margen) Nueva();
            _y -= tamano * Interlinea;
        }

        private void Linea(double abajo)
        {
            _y -= abajo;
            _paginas[^1].Append(CultureInfo.InvariantCulture, $"0.8 G 0.5 w {Num(Margen)} {Num(_y)} m {Num(Derecha)} {Num(_y)} l S\n");
        }

        private void Escribir(string texto, double tamano, double x, bool negrita = false)
        {
            if (texto.Length == 0) return;
            var seguro = Legible(texto).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
            _paginas[^1].Append(CultureInfo.InvariantCulture, $"BT /{(negrita ? 'B' : 'N')} {Num(tamano)} Tf {Num(x)} {Num(_y)} Td ({seguro}) Tj ET\n");
        }

        private void ALaDerecha(string texto, double tamano, double derecha, bool negrita) =>
            Escribir(texto, tamano, derecha - Medir(texto, tamano, negrita), negrita);

        private static string Num(double valor) => valor.ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>Parte el texto en renglones que quepan; una palabra más larga que el renglón se corta.</summary>
        private static List<string> Partir(string texto, double tamano, bool negrita, double ancho)
        {
            var renglones = new List<string>();
            var actual = "";
            foreach (var palabra in texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                var resto = palabra;
                while (true)
                {
                    var junto = actual.Length == 0 ? resto : $"{actual} {resto}";
                    if (Medir(junto, tamano, negrita) <= ancho)
                    {
                        actual = junto;
                        break;
                    }
                    if (actual.Length > 0)
                    {
                        renglones.Add(actual);
                        actual = "";
                        continue;
                    }
                    var cabe = resto.Length;
                    while (cabe > 1 && Medir(resto[..cabe], tamano, negrita) > ancho) cabe--;
                    renglones.Add(resto[..cabe]);
                    resto = resto[cabe..];
                    if (resto.Length == 0) break;
                }
            }
            if (actual.Length > 0 || renglones.Count == 0) renglones.Add(actual);
            return renglones;
        }

        /// <summary>Las letras incluidas tienen tildes y eñes, pero no emojis ni otros alfabetos: esos salen como "?".</summary>
        private static string Legible(string texto) =>
            string.Concat(texto.Normalize().Select(c => c is >= ' ' and <= '~' or >= '¡' and <= 'ÿ' ? c : c is '–' or '—' ? '-' : '?'));

        private static double Medir(string texto, double tamano, bool negrita)
        {
            var anchos = negrita ? AnchosNegrita : AnchosNormal;
            return Legible(texto).Sum(c => anchos[SinTilde(c) - ' ']) * tamano / 1000;
        }

        /// <summary>Una letra con tilde mide lo mismo que sin ella. Los demás signos se miden como una "o".</summary>
        private static char SinTilde(char c) => c <= '~' ? c : c.ToString().Normalize(NormalizationForm.FormD)[0] is >= ' ' and <= '~' and var letra ? letra : 'o';

        /// <summary>Ancho oficial de cada letra de Helvetica, del espacio a la "~", en milésimas del tamaño.</summary>
        private static readonly int[] AnchosNormal =
        [
            278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
            1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
            333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
        ];

        private static readonly int[] AnchosNegrita =
        [
            278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
            975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
            333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500, 389, 280, 389, 584,
        ];
    }
}
