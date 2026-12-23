# Vaivén

Mueve el ratón cada cierto tiempo para que Windows no se dé por inactivo, **donde tú elijas** y sin estorbarte.

![Vaivén en marcha](docs/captura.png)

Un solo archivo de menos de 1 MB para Windows 10 y 11. No se instala: descarga `Vaiven.exe` de [Versiones](https://github.com/pagrico/vaiven/releases/latest), guárdalo donde quieras y ábrelo.

## Qué hace

- **Dónde:** en la pantalla que uses, en una o varias pantallas, en una zona que dibujas o dentro de la ventana de una aplicación (también solo si está en primer plano).
- **Cómo:** seis recorridos con la amplitud y la velocidad que quieras. Además, clic, rueda o una tecla.
- **Cuándo:** intervalo fijo o variable, horario por días con descanso, parada automática y espera con batería.
- **Te cede el ratón:** si lo tocas, lo suelta al instante y espera a que pares.
- **A tu manera:** tema claro u oscuro, cinco colores, atajo global (`Ctrl + Alt + V`), bandeja e inicio con Windows.

## Límites

- No hace clic si otra ventana tapa la aplicación elegida, ni sobre el propio Vaivén.
- Windows no deja controlar ventanas abiertas como administrador, ni la pantalla de bloqueo.
- El `.exe` no está firmado: la primera vez Windows puede avisar. Entra en «Más información» y «Ejecutar de todas formas».

Para actualizar, pulsa **Actualizar** en Ajustes o en el aviso que sale arriba cuando hay una versión nueva. Vaivén pregunta a GitHub por la última versión al abrirse y una vez al día; no envía ningún dato tuyo.

Los ajustes se guardan en `%APPDATA%\Vaiven\ajustes.xml`.

## Compilar

No hay que instalar nada, usa el compilador que Windows ya trae (C# 5):

```powershell
.\compilar.ps1
```

## Publicar una versión

```powershell
.\publicar.ps1 1.1.0
```

Cambia el número de versión, compila, comprueba, guarda los cambios y los sube. GitHub crea la versión con el `.exe` en un par de minutos.
