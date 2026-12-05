<!-- modulo: electrico -->
<!-- orden: 20 -->
# Instalaciones eléctricas

Dibuja el esquema de mando y el de potencia en la misma hoja y simúlalo en tiempo real: pulsas con el ratón y ves cómo actúan contactores, relés y temporizadores, cómo arrancan los motores y cuándo disparan las protecciones.

> Para empezar: **Archivo › Ejemplos** › «Arranque directo con autorretención», pulsa `▶` y haz clic en el pulsador de marcha.

## Dibujar un esquema
<!-- contexto: Esquema -->
<!-- palabras: colocar, cablear, cable, borne, mover, girar, borrar, libreria, componente -->
- **Colocar**: elige un componente en la librería de la izquierda y haz clic en la hoja. Clic derecho o `Esc` para terminar.
- **Cablear**: clic en un borne y clic en otro. Con `Mayús` sigues cableando desde el último borne.
- **Editar**: arrastra para mover, `R` gira 90°, `Supr` borra. A la derecha cambias designación, parámetros, numeración de bornes y el aparato de catálogo.

Al pasar el ratón por un componente de la librería aparece abajo una vista ampliada con los bornes numerados, la descripción y las referencias de catálogo, para verlo antes de colocarlo.

## Páginas, portada y cajetín
<!-- contexto: Páginas -->
<!-- palabras: pagina, hoja, portada, cajetin, rotulo, datos del proyecto, cliente, revision, indice, columnas -->
Un esquema es un **proyecto con varias hojas**. Arriba a la izquierda está la lista **Páginas del proyecto**:

- Clic en una hoja para verla. `＋ Hoja` añade una hoja después de la actual; `✎` (o doble clic) cambia su nombre y su descripción; `↑` `↓` la ordenan; `🗑` la borra con lo que tiene dibujado.
- `Portada` añade una primera hoja con el título, los datos del proyecto y el índice de hojas.
- **Archivo › Datos del proyecto…**: título, empresa, cliente, obra, número, quién dibujó, fecha y revisión. Salen en la portada y en el **cajetín** de abajo de cada hoja, junto con el nombre de la hoja y «Hoja 2 / 5».
- Cada hoja tiene un marco con **columnas numeradas** arriba y **filas con letra** a la izquierda, para decir dónde está cada cosa («hoja 3, columna 4»).

La simulación usa todas las hojas a la vez: la bobina `KM1` de la hoja de mando mueve los contactos `KM1` dibujados en la hoja de potencia. Los conductores van dentro de una misma hoja; para seguir un conductor en otra hoja usa una **flecha de potencial**. Los esquemas `.selx` antiguos se abren como un proyecto de una sola hoja.

## Flechas de potencial y referencias cruzadas
<!-- palabras: flecha de potencial, continuacion, salto de hoja, referencia cruzada, contactos de la bobina, donde esta, columna, L1, N, 24V -->
- **Flecha de potencial** (librería › Medida y conexión): cablea el conductor hasta la flecha y ponle un nombre (`L1`, `N`, `24V`, `X1:5`…). Todas las flechas con el mismo nombre son el mismo conductor, también en la simulación. Al lado se ve dónde sigue: `→ /3.2` es hoja 3, columna 2. Si sale en rojo «sin continuación», falta la otra flecha.
- **Bajo cada bobina** aparece la lista de sus contactos con el tipo y el sitio: `Principal /2.1`, `NA /3.4`, `NC temp. /3.5`.
- **Junto a cada contacto** sale dónde está su bobina: `bobina /3.1`.
- **Doble clic** en una flecha salta a la otra; en un contacto, a su bobina; en una bobina, a su primer contacto de otra hoja.

Ejemplo: **Archivo › Ejemplos › Estrella-triángulo en varias hojas** (portada, potencia y mando, con L1 y N pasando de hoja).

## Seleccionar varios y macros
<!-- palabras: macro, plantilla, bloque, reutilizar, seleccionar varios, rectangulo, ctrl+a, copiar varios, salida a motor, marcha paro -->
- **Seleccionar varios**: Ctrl o Mayús + arrastrar en el fondo dibuja un rectángulo y coge los símbolos que quedan enteros dentro. **Ctrl+A** coge toda la hoja. Arrastra uno para mover todos; **Supr** los borra; **Ctrl+C / Ctrl+V** los copia con sus conductores y nombres nuevos.
- **Editar › Insertar macro…**: trozos de circuito listos (★ de serie: salida a motor con guardamotor y contactor, marcha-paro con autorretención, pilotos de marcha y disparo, alimentación del mando) y los tuyos. Elige uno, pulsa **Poner en la hoja** y haz clic donde quieras la esquina superior izquierda.
- Al ponerla, cada aparato toma el **siguiente nombre libre** (si ya hay KM1, la bobina y su contacto pasan a KM2). Las flechas de potencial (L1, N…) y los bornes conservan su nombre, para que se unan con lo que ya tienes.
- **Editar › Guardar selección como macro…** guarda lo seleccionado con sus conductores (en la carpeta de datos del programa, archivo `.smacro`). Con **Importar .smacro…** traes las de otro ordenador.

## Importar un dibujo DXF
<!-- palabras: dxf, autocad, cad, plano de planta, importar dibujo, fondo, logotipo, dwg, calcar -->
**Archivo › Importar DXF en una hoja nueva…** trae un dibujo de AutoCAD u otro programa de CAD (plano de la nave, disposición de máquinas, un esquema antiguo para redibujarlo encima). Se pone en una hoja nueva detrás de la que ves, ajustado a la hoja sin deformarlo, en gris.

- Lee líneas, polilíneas (también con tramos curvos), círculos, arcos, elipses, splines, textos y bloques insertados (con su escala y giro). Los sombreados e imágenes se saltan; la barra de estado dice cuántos.
- Encima puedes colocar símbolos y cablear como en cualquier hoja. El dibujo sale en el PDF del proyecto, pero no es parte del circuito.
- **Editar › Quitar el dibujo DXF de la hoja** lo borra.
- Los `.dwg` no se pueden leer: guárdalos como DXF desde tu programa de CAD.

## Informes y PDF del proyecto
<!-- palabras: informe, lista de materiales, bom, plano de bornes, regleta, lista de cables, conductores, indice, pdf, imprimir, csv, excel -->

**Archivo › Informes del proyecto…** saca del esquema, cada vez que lo abres, cinco listas:

- **Índice de hojas**: número, nombre y descripción de cada hoja.
- **Lista de aparatos**: cada designación una vez (la bobina y los contactos de KM1 son un solo aparato), con sus partes y dónde está cada una (/hoja.columna).
- **Lista de materiales**: cantidad de cada aparato para pedirlo. Se agrupan por el campo «Referencia»; los que no la tienen, por tipo.
- **Plano de bornes**: cada regleta (bornes con la misma designación, p. ej. X1) con sus bornes en orden, el número de hilo y a qué va conectado cada uno, también al otro lado de una flecha de potencial.
- **Lista de conductores**: cada hilo con su número y sus dos extremos (KM1:A1 → S2:14). Numera antes los hilos con **Editar › Numerar hilos**.

Cada lista se guarda en CSV para Excel. **Archivo › Exportar PDF del proyecto…** junta la portada, todas las hojas (sin la rejilla) y los informes en un PDF A3 apaisado. En el PDF los acentos y la ñ salen sin tilde.

## Designaciones: KM1, F2, S1…
<!-- palabras: designacion, nombre, iec 81346, km1, contacto auxiliar, bobina, mismo aparato -->
Todo lo que tiene la **misma designación es un mismo aparato**. La bobina `KM1` mueve todos los contactos `KM1`, estén donde estén en la hoja. El relé térmico `F2` abre su contacto `F2` (95-96). Un pulsador doble son dos contactos `S1`.

Así puedes dibujar la bobina en el circuito de mando y los contactos principales en el de potencia, como en un esquema real.

## Simular y accionar
<!-- palabras: simular, pulsar, pulsador, rearmar, disparo, fusible, diferencial, boton de prueba, carga del motor -->
Pulsa `▶` y luego:
- Clic en pulsadores, interruptores, setas, finales de carrera y captadores para accionarlos.
- Clic en un magnetotérmico, guardamotor o diferencial para abrirlo o rearmarlo. `Mayús+clic` en un diferencial pulsa su botón de prueba.
- Clic en un fusible fundido para reponerlo.
- Con un motor seleccionado puedes cambiar su carga; con el variador, su consigna.

## Ver la corriente y las tensiones
<!-- palabras: corriente animada, tension, colores, puntos amarillos, falstad -->
Con los botones de la barra, los cables se colorean con su tensión instantánea (verde positiva, rojo negativa, gris sin tensión) y unos puntos amarillos los recorren con la corriente. En continua avanzan; en alterna van y vienen, despacio para poder seguirlos. Cuanto más rápidos, más corriente.

## Qué componentes hay
<!-- palabras: libreria, contactor, rele, temporizador, magnetotermico, guardamotor, termico, diferencial, motor, transformador, variador, lampara, piloto -->
- **Alimentación**: red 3F+N+PE, monofásica, fuente de continua.
- **Mando**: pulsadores NA/NC, seta de emergencia, interruptores, conmutadores, cruzamiento, selector I-0-II, finales de carrera, captadores (flotador, presostato, termostato, detector).
- **Bobinas**: contactor, relé, temporizadores a la conexión y a la desconexión, intermitente, telerruptor.
- **Protecciones**: fusibles gG/aM, magnetotérmicos de 1 a 4 polos (curvas B, C, D), guardamotor, relé térmico (clase 10, 20, 30), diferencial.
- **Receptores**: lámpara, piloto, timbre, resistencia, electroválvula.
- **Motores**: trifásicos de 3 y 6 bornes, monofásico con condensador.
- **Transformadores y variador de frecuencia**, **PLC compacto**, voltímetro y amperímetro.

## PLC dentro del esquema
<!-- palabras: plc, automata, kf1, entradas, salidas, ladder, texto estructurado, 24v -->
El **PLC compacto** (`KF1`) lleva dentro la CPU de la pestaña PLC. Sus entradas I0.0-I0.7 miden la tensión real del borne respecto a M: se activan con 15 V o más (con más de 36 V se dañan). Sus salidas Q0.0-Q0.7 son relés con común 1L que cierran contactos de verdad en el circuito. Sin 24 V DC entre L+ y M, las salidas quedan abiertas.

El programa se escribe en Propiedades (texto estructurado, direcciones `%IX0.0` y `%QX0.0`) o se carga un `.ladder.json` guardado en la pestaña PLC. Los LED verdes del símbolo son las entradas y los ámbar, las salidas.

## Variador de frecuencia
<!-- palabras: variador, frecuencia, rampa, giro, stf, str, consigna, v/f -->
El variador sigue la ley V/f, con rampas de aceleración y deceleración e inversión de giro (STF/STR) pasando por 0 Hz. Falla por sobrecorriente o sobrecarga; clic sobre él para rearmarlo. Lo que cuelga de U-V-W trabaja a la frecuencia del variador. Si unes su salida a la red, el simulador te avisa.

## Aparatos reales y catálogos
<!-- palabras: catalogo, csv, schneider, siemens, abb, referencia, fabricante, excel, datos de placa -->
Al seleccionar un componente aparece **Aparato de catálogo** para aplicarle una referencia real (Schneider, Siemens, ABB, motores IE3…) con sus datos de placa.

Para añadir más referencias, **Archivo › Importar catálogo CSV…** con columnas `Fabricante;Referencia;Tipo;Descripción;Parámetros`. Sirve para tablas copiadas de catálogos o exportadas desde Excel.

## Símbolos de QElectroTech
<!-- palabras: qelectrotech, elmt, importar simbolo -->
**Archivo › Importar símbolos QElectroTech…** lee archivos `.elmt`. Se conserva su dibujo y sus bornes, y el comportamiento se deduce del propio archivo (bobina, contacto NA, NC o temporizado) o del nombre. Lo que no se reconoce queda como dibujo con bornes.

## ¿Por qué no arranca el motor?
<!-- palabras: motor no arranca, no gira, no funciona, falta fase -->
Revisa, en este orden:
1. Que la bobina del contactor tenga la misma designación que sus contactos principales (por ejemplo `KM1` en los dos).
2. Que el circuito de mando cierre: el contacto del térmico (95-96) y la seta deben estar cerrados.
3. Que no haya disparado una protección (clic para rearmar).
4. Que lleguen las tres fases: con una sola fase menos, el motor no arranca y se calienta.

## ¿Por qué no se queda enganchado el contactor?
<!-- palabras: autorretencion, enclavamiento, se suelta, retencion -->
Falta la autorretención: un contacto auxiliar NA del propio contactor (13-14) en paralelo con el pulsador de marcha. Mira el ejemplo «Arranque directo con autorretención».

## ¿Por qué dispara el magnetotérmico al arrancar?
<!-- palabras: dispara, salta, corto, cortocircuito, curva -->
Puede ser un cortocircuito real (los cortos dan kA) o la corriente de arranque del motor. Para motores usa curva C o D, o un guardamotor ajustado a la corriente del motor.

## ¿Qué ejemplos hay?
<!-- palabras: ejemplos, estrella triangulo, inversion de giro, conmutada, telerruptor, minutero, cascada, garaje -->
Arranque directo, inversión de giro con enclavamiento, estrella-triángulo, luz conmutada desde tres puntos, telerruptor y minutero, bomba con flotador y selector, cintas en cascada, puerta de garaje, cuadro de vivienda con diferencial, transformador de mando 230/24 V, variador con dos sentidos y marcha-paro con PLC.

## Bloquear un componente

Clic derecho sobre un símbolo › **Bloquear posición**: ya no se mueve ni gira sin querer (aparece un candado azul). Vuelve a pulsarlo, o **Desbloquear**, para soltarlo. Se guarda en el archivo.
