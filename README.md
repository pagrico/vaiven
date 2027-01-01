# Vaivén

Mueve el ratón cada cierto tiempo para que Windows no se dé por inactivo, **donde tú elijas** y sin estorbarte.

![Vaivén en marcha](docs/captura.png)

Para Windows 10 y 11, menos de 1 MB. Descárgalo de [Versiones](https://github.com/pagrico/vaiven/releases/latest):

- **`Vaiven-Instalador.exe`** lo instala para tu usuario, sin permisos de administrador, con accesos directos. Se desinstala desde Windows, como cualquier programa.
- **`Vaiven.exe`** es el mismo programa sin instalar: guárdalo donde quieras y ábrelo.

## Qué hace

- **Dónde:** la pantalla que uses, una o varias pantallas, las zonas que dibujes o la ventana de una aplicación. Un mapa enseña dónde va a moverse.
- **Cómo:** trece recorridos, uno de ellos dibujado por ti, con la amplitud, la velocidad y la aceleración que quieras. Además, clic, rueda o una tecla, apagados hasta que los actives.
- **Cuándo:** intervalo fijo o variable, horario semanal con varios periodos al día, descansos y límites.
- **Te cede el ratón:** si lo tocas, lo suelta al instante y espera a que pares. También puede esperar a pantalla completa, con ciertas aplicaciones o con batería.
- **Perfiles:** varias configuraciones que se cambian desde Inicio, la bandeja o un atajo, y se exportan a un archivo.
- **A tu manera:** claro u oscuro, tres tonos, cinco colores, tamaño de la interfaz y cinco atajos globales.
- **Para saber qué pasa:** historial, estadísticas y diagnóstico, solo en tu equipo.

![Los recorridos de Vaivén](docs/movimiento.png)

## Límites

- No hace clic si otra ventana tapa la aplicación elegida, ni sobre el propio Vaivén.
- Windows no deja controlar ventanas abiertas como administrador, ni la pantalla de bloqueo.
- El `.exe` no está firmado: la primera vez Windows puede avisar. Entra en «Más información» y «Ejecutar de todas formas».

Para actualizar, pulsa **Actualizar** en Ajustes o en el aviso que sale arriba cuando hay una versión nueva. Antes de instalarla comprueba que la descarga coincide con la publicada, y si algo falla sigue con la que tenías. Vaivén pregunta a GitHub por la última versión al abrirse y una vez al día (se puede desactivar); no envía ningún dato tuyo ni registra lo que escribes.

Los ajustes se guardan en `%APPDATA%\Vaiven\vaiven.xml` y el historial en `historial.txt`. Con `Vaiven.exe --datos <carpeta>` se abre una copia independiente, con sus propios ajustes.

## Compilar

No hay que instalar nada, usa el compilador que Windows ya trae (C# 5):

```powershell
.\compilar.ps1
```

## Publicar una versión

```powershell
.\publicar.ps1 2.0.1
```

Escribe antes las novedades en [NOVEDADES.md](NOVEDADES.md), bajo el número de la versión. El script cambia el número de versión, compila, comprueba, guarda los cambios y los sube. GitHub crea la versión con el instalador y el `.exe` en un par de minutos. Los dos son el mismo archivo con distinto nombre, y el botón **Actualizar** usa `Vaiven.exe`: no cambies esos nombres.
