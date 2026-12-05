<!-- modulo: tableros -->
<!-- orden: 22 -->
# Tableros eléctricos

Diseña el **tablero por dentro y por fuera**: la envolvente, la placa de montaje con sus carriles DIN y canaletas, dónde va cada aparato, los mandos de la puerta, el recorrido y el largo de cada hilo, las regletas de bornes y la lista de materiales. Todo sale del esquema de **Instalaciones eléctricas**, así que no se dibuja dos veces.

> Para empezar: **Archivo › Ejemplos** › «Arranque estrella-triángulo». Mira la placa, la puerta y la **Vista 3D**, y después las pestañas **Cableado** y **Materiales**.

Las medidas son las habituales del mercado (módulos de 18 mm, contactores de 45 mm, pulsadores de Ø22 mm…) sin marca: escribe la referencia de tu fabricante en cada aparato.

## Crear el tablero desde un esquema
<!-- palabras: importar, esquema, selx, instalaciones electricas, generar, desde esquema, enlazar -->
- **Archivo › Nuevo desde el esquema de Instalaciones eléctricas** usa el esquema que tengas abierto en esa pestaña.
- **Archivo › Nuevo desde un esquema .selx…** lo lee de un archivo.

El programa junta en **un aparato** todo lo que tiene la misma designación (la bobina, los polos y los contactos de `KM1` son un solo contactor), elige su modelo y medidas, decide si va en la **placa**, en la **puerta** (pulsadores, setas, selectores, pilotos, instrumentos) o **fuera** (motores, lámparas, captadores, la acometida) y crea las **regletas**: `X0` para la alimentación y `X1` para lo que sale al campo. Después elige la envolvente normalizada más pequeña en la que cabe todo y lo coloca en filas.

Si cambias el esquema, pulsa `🔄 Actualizar desde el esquema`: añade lo nuevo en el primer hueco libre, quita lo que ya no está y deja en su sitio lo que ya habías colocado.

## Importar un plano en PDF
<!-- palabras: pdf, plano, importar pdf, eplan, solidworks electrical, autocad electrical, leer plano, otro programa, cad, ocr, shx, letras dibujadas, escaneado -->
**Archivo › Importar plano PDF…** lee un plano eléctrico hecho con otro programa (EPLAN, SolidWorks Electrical, AutoCAD Electrical, See Electrical…) y monta el tablero solo:

1. Busca las **designaciones** de los aparatos (`-Q1`, `-KM1`, `=A1+B2-K3`…) en todas las páginas.
2. En la **lista de materiales** lee la descripción, la referencia y el calibre (`C16`, `25 A`, `9-14 A`, `3P`, `5,5 kW`), y con eso decide qué es cada aparato y su ancho.
3. En las **listas de cables** y los **planos de bornes** lee qué borne va con cuál (`-KM1:2 → -X1:1`, o en columnas `-KM1 | 2 | -X1 | 1`), con el número de hilo, la sección y el color. En los esquemas lee las **etiquetas de los hilos** con origen y destino, como las de SolidWorks Electrical: `CB1(3) / CB120(4)` une el borne 3 de CB1 con el 4 de CB120, y `TB-120L-1(1)` es el borne 1 de la regleta TB-120L.
   También entiende la nomenclatura americana (CB, TB, PS, CR, PB, PL…), los instrumentos ISA (PIT-3202 transmisor, PSH-81A presostato, FCV-3201 válvula: van al campo) y los módulos de entradas y salidas de los controladores (C1-DI, DO-C1, C2R1).
4. Elige la envolvente, coloca los aparatos en carriles con sus canaletas, pone los mandos en la puerta, tiende los hilos, saca los cables de campo y calcula si hace falta ventilador.

El informe de lo que encontró y lo que supuso sale arriba en **Comprobaciones** (líneas «Plano PDF»). Después puedes mover, cambiar medidas o referencias como en cualquier tablero y guardarlo como `.tablero`.

Ten en cuenta:
- **Letras dibujadas.** Muchos programas (SolidWorks Electrical, AutoCAD con fuentes SHX) exportan las letras como rayitas, no como texto. Esas páginas se pasan por un **reconocedor de texto (OCR)**: en Windows 10/11 el que trae Windows, sin instalar nada (si no, Tesseract si está instalado). Tarda unos segundos por página; la barra de estado dice por cuál va. El OCR puede confundir letras parecidas (B/8, O/0, I/1): las variantes de una misma designación se juntan solas, pero revisa la lista del informe.
- Solo se lee el **texto** del PDF, no los dibujos. Lo que está solo dibujado (una línea entre dos bornes sin lista de cables) no se puede leer: los aparatos salen colocados pero sin esos hilos. Si tu programa de CAD puede sacar la lista de cables o de bornes, inclúyela en el PDF.
- Un PDF **escaneado** (una foto del papel) también pasa por el OCR, con peor resultado cuanto peor sea la imagen.
- Los aparatos que no reconoce quedan como «Aparato genérico» y el informe los nombra para que los revises.

## Dos maneras de trabajar con el plano
<!-- palabras: enlazar, vincular, asociar, plano, panel, tarjeta, modulo, uno a uno, acomodar, armario, elegir armario, mi panel, a mano -->
Al terminar de leer el PDF, una ventana pregunta cómo lo quieres:

1. **Montar el tablero con el plano.** Dices en qué armario: que lo elija el programa (el más pequeño en el que cabe todo), el de tu tablero actual, uno de la librería (Rittal, Eaton, Hoffman, Schneider, ABB…) o uno a medida, y si es de **doble frente**. El programa pone todo, con carriles, canaletas e hilos. Después mueves cada aparato a tu gusto: los hilos se vuelven a tender solos.
2. **Enlazar con el tablero que tengo abierto.** Para cuando ya armaste el panel a tu manera (aparatos de la librería, tarjetas, módulos). No se mueve nada: en la ventana **Enlazar con el plano** cada aparato del plano tiene una lista para elegir **cuál es en tu tablero**. Al enlazarlo, toma la designación del plano y los bornes que le falten, y le llegan sus hilos. Sigue con su modelo y en su sitio.
   - `✨ Enlazar los que coinciden` enlaza solos los que tienen la misma designación, o la misma referencia cuando solo hay uno de cada lado.
   - Si en tu tablero falta un aparato, elige **Ponerlo en el tablero** (o `＋ Poner todos los que faltan`) y se coloca en el primer hueco libre.
   - Los motores, captadores y demás aparatos de campo no se enlazan: llegan por su regleta y su cable.

Lo leído del plano se guarda con el `.tablero`, así que puedes seguir enlazando otro día con `🔗 Enlazar con el plano` (barra, menú **Editar** o clic derecho en un aparato). También aparece en **Propiedades** de cada aparato: «En el plano … es…». En **Comprobaciones** se avisa de los aparatos del plano que aún no están enlazados.

## Placa de montaje
<!-- contexto: Placa de montaje -->
<!-- palabras: placa, mover, arrastrar, carril, din, canaleta, iman, colocar, aparato, zoom, seleccionar, varios, conjunto, grupo, rectangulo, regla, rejilla, cuadricula, grid, milimetros, centimetros, medidas -->
- **Mover**: arrastra un aparato. Se centra solo en el carril más cercano y se pega a los aparatos de al lado. Con las flechas se mueve 1 mm (con `Mayús`, 10 mm).
- **Añadir**: `🧩 Añadir aparato` (lo pone en el primer hueco libre), `➖ Carril DIN`, `▭ Canaleta H` y `▯ Canaleta V`.
- **Borrar**: `🗑 Borrar` o `Supr`. **Deshacer**: `Ctrl+Z`.
- **Seleccionar varios**: `Ctrl` o `Mayús` + clic añade o quita uno (con `Ctrl` + arrastrar sobre un aparato, en cambio, sacas una copia); `Ctrl` o `Mayús` + arrastrar en una zona vacía dibuja un rectángulo (con `⬚ Selección por área` activado basta arrastrar). Hacia la derecha elige lo que queda dentro entero; hacia la izquierda, también lo que toca. `Ctrl+A` selecciona todo y `Esc` nada. Con varios elegidos, arrastra uno para mover el conjunto, usa las flechas o pulsa `Supr` para borrarlos.
- **Medidas**: `📏 Reglas` pone reglas arriba y a la izquierda, con el cero en la esquina de la placa (en la puerta, en su esquina); el desplegable de al lado las cambia entre `mm` y `cm`. Abajo a la derecha se ve dónde está el ratón, y al arrastrar, la posición y el tamaño de lo que mueves, en mm y en cm.
- **Rejilla**: `▦ Rejilla` la muestra u oculta; elige el cuadro (1 mm, 5 mm, 1 cm, 2,5 cm, 5 cm o 10 cm). Cada 10 cuadros la línea es más marcada. Con `Imán a la rejilla` lo que arrastras cae en sus líneas (los aparatos de carril siguen centrados en el carril).
- **Vista**: rueda para acercar; para desplazar, arrastra con el botón izquierdo sobre una zona vacía (o con el derecho o el central); `⤢ Ajustar` para encuadrar.
- `〰 Hilos` dibuja el recorrido de cada conductor por las canaletas, con su color. Al seleccionar un aparato se resaltan sus hilos.
- `⚙ Distribuir` vuelve a elegir la envolvente y a colocarlo todo.

Los aparatos con algún problema (solapados, fuera de la placa, tapando una canaleta…) se marcan con un recuadro rojo discontinuo.

### Largo y esquinas de las canaletas
<!-- palabras: canaleta, largo, alargar, acortar, estirar, punta, esquina, union, 90, inglete, diagonal, 45, corte recto, tapa -->
- **Cambiar el largo con el ratón**: haz clic en una canaleta y arrastra uno de los **cuadritos azules** de sus puntas. Va de 5 en 5 mm y se pega a los bordes de las otras canaletas para que las esquinas casen justas. También puedes escribir el **Largo** en Propiedades.
- **Esquinas**: cuando dos canaletas se unen a 90° (una horizontal y una vertical que acaban en el mismo sitio), Propiedades › **Esquinas** deja elegir para cada esquina:
  - **Corte de la canaleta**: *en diagonal (inglete a 45°)*, *recto, sigue la horizontal* o *recto, sigue la vertical*. El largo de las dos canaletas se ajusta solo, así la lista de materiales da el largo que hay que cortar.
  - **Corte de la tapa**: *en diagonal* o *recto*, aparte del de la canaleta (por ejemplo, canaleta recta y tapa a inglete).
- `Todas en diagonal` y `Todas rectas` cambian de una vez todas las esquinas de la cara.
- En la placa la diagonal se ve en el contorno; si la tapa va cortada distinto que la canaleta, su corte se marca con una línea discontinua. En la **Vista 3D** se ven los dos cortes (quita las **Tapas de canaleta** para ver el de la canaleta).
- Las uniones en **T** (una canaleta que llega al costado de otra) siempre van rectas.

## Colocar con medidas, alinear y repartir
<!-- palabras: colocar, medidas, cota exacta, punto de agarre, centro, esquina, repetir, copias en fila, alinear, repartir, mismo hueco, distribuir -->
- **Editar › Colocar con medidas…** (o clic derecho en el aparato, carril o canaleta): elige el **punto de agarre** (una esquina, el centro de un lado o el centro) y escribe dónde va en mm, medido desde la esquina superior izquierda de la placa (de la puerta o de la cara, si está ahí).
- En la misma ventana, **Repetir en fila** añade copias a una distancia fija (p. ej. 4 copias cada 45 mm en X). Los aparatos toman el siguiente nombre libre (KM1 → KM2…).
- **Editar › Alinear**: selecciona varios (Ctrl + clic) y los alinea a la izquierda, derecha, arriba, abajo o por el centro con el **primero que seleccionaste**.
- **Editar › Repartir**: con tres o más seleccionados, deja el mismo hueco entre uno y otro sin mover el primero ni el último.
- Lo bloqueado (clic derecho › Bloquear posición) no se mueve.

## Árbol del armario
<!-- palabras: arbol, estructura, navegador, buscar aparato, carril, canaleta, donde esta -->
A la izquierda, junto a **Librería**, la pestaña **Árbol del armario** lista todo: la envolvente, la placa con cada carril y sus aparatos en orden, lo que está fuera de carril, las canaletas, la puerta, el techo, el suelo y los laterales. Clic en una rama la muestra y la selecciona (cambia de pestaña y de cara si hace falta). Arriba hay un buscador (KM1, carril, canaleta…).

## Puerta
<!-- contexto: Puerta -->
<!-- palabras: puerta, pulsador, seta, piloto, selector, instrumento, mando, frente, 22 mm -->
Los mandos y pilotos van en la puerta. Arrástralos igual que en la placa. En gris claro se ve lo que hay detrás en la placa: si un mando cae encima de un aparato muy profundo, **Comprobaciones** avisa de que la puerta no cerrará. Sus hilos pasan a la placa por la bisagra (izquierda) con un bucle de 30 cm para poder abrir.

Para pasar un aparato de la placa a la puerta (o al revés), cambia su **Ubicación** en Propiedades.

## Canaletas, prensaestopas y ventilación
<!-- contexto: Techo / suelo y laterales -->
<!-- palabras: canaleta, ducto, bandeja, cablofil, lina 25, panduit, phoenix, prensaestopas, glandula, gland, skintop, blueglobe, ventilador, filtro, rejilla, ventilacion, techo, suelo, lateral, rittal, pfannenberg, climasys -->
El botón `🌀 Canaletas y accesorios` tiene tres librerías por marca:

- **Canaletas y bandejas (placa)**: canaletas ranuradas Phoenix Contact CD, Legrand Lina 25 y Panduit Type G (también la de dedos estrechos Type F y la cerrada Type C), y bandejas de rejilla Legrand Cablofil y perforadas. Elige si va horizontal o vertical. En una canaleta ya puesta, cambia el modelo en Propiedades › **Modelo de fabricante**. En 3D se ven sus ranuras y su color, y la lista de materiales lleva su referencia.
- **Prensaestopas**: metálicos (LAPP SKINTOP MS-M de M12 a M63 y PFLITSCH blueglobe) y de plástico (LAPP SKINTOP ST-M, Hager VZ y Phoenix Contact G-INS en negro, gris o gris claro). Van al suelo, en fila, sin tocarse.
- **Ventilación**: ventiladores con filtro y filtros de salida Rittal TopTherm, Pfannenberg PF/PFA y Schneider ClimaSys, y rejillas de lamas sin filtro. Van a la puerta: el ventilador abajo y la salida arriba (el aire entra fresco por abajo y sale caliente por arriba).

`⚙ Poner prensaestopas y ventilación automáticamente` (también en **Editar**) pone un prensaestopas por cada cable de campo, del tamaño que pide su manguera, y, si el cálculo de temperatura lo pide, el ventilador Rittal que llega y su filtro de salida.

La pestaña **Techo, suelo y laterales** muestra la caja desplegada: el techo arriba, el suelo abajo y los dos laterales a los lados, con la puerta en medio de referencia. Arrastra un prensaestopas, un ventilador o una rejilla para moverlo, también de una cara a otra. También se cambia la cara en Propiedades › **Ubicación** (Puerta, Techo, Suelo, Lateral izquierdo o derecho).

El caudal de los ventiladores colocados entra en el cálculo de temperatura. **Comprobaciones** avisa si algo se sale de su cara, si dos se tocan, si hay ventilador sin salida de aire, si el ventilador queda más alto que la salida o si se pone una rejilla en el techo.

Las medidas de cada modelo dicen de qué ficha salen; las que no se pudieron leer en una ficha oficial salen como «medida típica» y hay que comprobarlas. Si bajas el STEP oficial de la web del fabricante (Rittal, Pfannenberg, LAPP, Phoenix Contact…), impórtalo con **Archivo › Importar librería de fabricante**: el programa reconoce ventiladores, rejillas y prensaestopas por el nombre y los pone en la cara que toca.

El ejemplo **Variador con ventilación, prensaestopas y canaletas de marca** (Archivo › Ejemplos) lo trae todo puesto.

## Bloquear la posición o el tamaño

Haz **clic derecho** sobre un aparato, un carril o una canaleta (en la placa, la puerta o en «Techo, suelo y laterales»):

- **Bloquear posición**: ya no se mueve, ni arrastrando, ni con las flechas, ni cambiando X/Y en Propiedades. «Distribuir» tampoco lo mueve: lo deja donde está y coloca lo demás.
- **Bloquear tamaño**: no se puede cambiar su ancho, alto, fondo ni largo, ni cambiarlo por otro modelo de la librería.
- **Bloquear todo**: las dos cosas. **Desbloquear** quita las dos.

Lo bloqueado lleva un candado en la esquina: **rojo** = todo bloqueado, **azul con P** = solo la posición, **morado con T** = solo el tamaño. Las mismas casillas están arriba en Propiedades. El bloqueo se guarda en el archivo .tablero.

## Vista 3D
<!-- contexto: Vista 3D -->
<!-- palabras: 3d, girar, puerta abierta, envolvente, ver, maqueta -->
El tablero en 3D: envolvente, placa, carriles, canaletas, aparatos, mandos de la puerta, prensaestopas, ventiladores y rejillas, y los hilos. Arrastra para girar, botón derecho para desplazar y rueda para acercar. Con el deslizador abres o cierras la puerta; las casillas ocultan la puerta, la envolvente o los hilos para ver mejor el interior.

## Girar el modelo 3D de un aparato
<!-- contexto: Giro del modelo 3D -->
<!-- palabras: girar, rotar, orientacion, cara, tumbado, de lado, al reves, modelo 3d, edz, step, placa, atras -->
Algunos modelos 3D de fabricante (paquetes .edz, STEP, escaneos) vienen con otra cara contra la placa: el frente mirando arriba, de lado o al revés. Selecciona el aparato y, en sus propiedades, **Giro del modelo 3D**:
- **¿Qué cara va contra la placa?**: la de atrás (como viene), la de abajo, la de arriba, la de delante, la izquierda o la derecha.
- `↺ −90°` y `↻ +90°` giran en cada eje: **X** (a lo ancho, lo vuelca hacia delante o atrás), **Y** (hacia fuera de la placa, lo gira como una rueda) y **Z** (vertical, lo pone de lado).
- **Ángulo libre**: cualquier ángulo en grados (45, 12,5…).

La vista previa enseña el aparato con un trozo de placa gris detrás. Al girar, ancho, alto y fondo pasan a ser los del modelo girado, y la placa, la puerta y la Vista 3D lo dibujan así. `Como viene` quita el giro y vuelve a las medidas de la ficha. `Recordar este giro` (o `Igual en los otros N`, si hay más aparatos de la misma referencia en el tablero) pone el giro a todos los iguales y lo recuerda: los que pongas después de esa referencia, en este o en otros tableros, saldrán ya girados. El giro se guarda en el archivo del tablero. Solo se pueden girar los aparatos con modelo 3D de librería; los genéricos ya salen bien colocados.

## Cableado y bornes
<!-- contexto: Cableado -->
<!-- palabras: cableado, hilos, de-a, lista de cableado, numero de hilo, seccion, calibre, awg, kcmil, mm2, puntera, terminal, ojal, horquilla, color, longitud, regleta, borne, cable de campo, manguera, reserva de cable, lazo, coca -->
- **Cableado**: cada hilo de borne a borne (`KM1:2 → F2:1`), con el **número de su potencial**, la sección, el color y el largo. Los hilos de un mismo potencial se encadenan del más alto al más cercano, para que ningún borne reciba más de dos.
- Colores: potencia negro, neutro azul claro, mando en alterna rojo, mando en continua azul oscuro, tierra verde-amarillo. La sección de potencia sale de la corriente de la protección; el mando, 1 mm² (0,75 mm² en continua).
- El largo va por las canaletas por el camino más corto, más 60 mm por punta para pelar y peinar, más la **reserva de cable** de cada conexión.
- **Reserva de cable**: en cada conexión el hilo sale del borne, entra en la canaleta, sigue un poco en sentido contrario a su camino, da la vuelta en **U** y regresa, de modo que la reserva queda **dentro de la canaleta**. Sirve para rehacer la punta o cambiar el aparato sin tender otro hilo. Se ve en la placa y en la **Vista 3D** (quita las **Tapas de canaleta** para ver los hilos por dentro) y se suma al largo; la columna «De ella, reserva» de la lista de cableado dice cuánto es. Se cambia en las propiedades del armario (sin nada seleccionado), apartado **Cableado**: 80 mm por punta de serie, 0 la quita.
- **Calibre del cable (mm² o AWG)**: en las propiedades del armario (sin nada seleccionado), apartado **Cableado**, elige si trabajas en **mm²** o en **AWG / kcmil** y el calibre de cada tipo de hilo (potencia, neutro, tierra, mando CA, mando CC); «Automático» deja el que sale del esquema. Para un potencial concreto, en la pestaña **Cableado** elige el hilo, escribe el calibre (`2,5`, `2,5 mm²`, `14 AWG`, `#12`, `1/0`, `250 kcmil`) y pulsa **Fijar calibre**; **A todos los de su tipo** lo pone a todos los hilos de ese tipo y **Volver al calculado** lo quita. Lo que fijas se guarda en el archivo y se respeta aunque se vuelva a generar el cableado desde el esquema. Si cambias a AWG, lo calculado pasa al calibre AWG que lo cubre (2,5 mm² → 12 AWG).
- **Terminales por calibre**: también en **Cableado**, elige qué va en las puntas: **punteras** (DIN 46228-4, con su color: 1 mm² roja, 1,5 negra, 2,5 azul, 4 gris, 6 amarilla…; puntera **doble** cuando dos hilos del mismo calibre van al mismo borne), **horquillas** u **ojales preaislados** (rojo 22–16 AWG, azul 16–14 AWG, amarillo 12–10 AWG). A la barra de tierra siempre va ojal y por encima de 16 mm² terminal tubular de compresión.
- **Bornes y cables**: el plano de cada regleta (qué hilo llega por dentro y qué cable sale por fuera) y la lista de **cables de campo** (por ejemplo `4G2,5` para un motor).

Cada lista tiene `📋 Copiar para Excel` y `💾 Guardar CSV…`. En **Archivo › Exportar listas (CSV)** están todas.

## Regletas: un borne por cable, puentes y reserva
<!-- palabras: regleta, borne, puente, puentes enchufables, reserva, bornes libres, X1, varios cables en un borne -->
- Al crear el tablero desde el esquema, cada cable que sale hacia fuera llega a **su propio borne**. Si dos cables llevan el mismo hilo (dos motores en paralelo, el neutro de varias lámparas…), sus bornes quedan juntos y se unen con un **puente enchufable** (la barra roja sobre la regleta). El hilo de dentro llega solo al primero.
- **Editar › Regletas** cambia esto: «Un borne por cable, con puentes» o «Cables del mismo hilo en un solo borne» (como antes), y añade **bornes de reserva** al final de X1 (2, 5 o 10). Las regletas se rehacen desde el esquema conservando su sitio.
- El **plano de bornes** (pestaña Bornes y cables) tiene la columna «Puente con», marca los de reserva, y la **lista de materiales** cuenta los puentes.
- Los tableros guardados antes siguen como estaban hasta que eliges una opción en Editar › Regletas.

## Lista de materiales
<!-- contexto: Materiales -->
<!-- palabras: materiales, bom, presupuesto, referencias, cantidad, pedido, compra -->
Agrupa los aparatos iguales en una línea con sus designaciones, y añade lo que se olvida: placa de montaje, metros de carril y de canaleta, bornes por sección, tapas y topes finales, metros de conductor por calibre y color (+10 % de recortes), los **terminales o punteras de cada calibre** (con las dobles donde van dos hilos), marcadores, mangueras y prensaestopas. Escribe la **referencia del fabricante** en Propiedades de cada aparato y aparecerá en su columna. Debajo, la tabla **Cable por calibre** suma los metros de cada calibre (todos los colores juntos) para pedir bobinas, y dice si el calibre lo fijaste tú o sale del esquema.

## Plano de taller (PDF y DXF)
<!-- palabras: plano de taller, taladros, recortes, taladrado de puerta, cotas, acotado, pdf, dxf, autocad, mecanizado, corte de carril, corte de canaleta -->
**Archivo › Plano de taller (PDF y DXF)…** prepara las hojas A3 que se llevan al taller, con marco y cajetín:

- **Envolvente**: alzado, perfil y planta con las medidas generales.
- **Placa de montaje**: carriles y canaletas con su largo de corte y su posición, y el centro de los aparatos que van atornillados directamente a la placa.
- **Puerta** (y puerta trasera en doble frente): cada taladro y recorte con su medida y la posición de su centro, medida desde la esquina superior izquierda de la puerta vista desde fuera.
- **Techo, suelo y laterales**: los taladros de prensaestopas (según su rosca, M20 → Ø20,5) y los recortes de ventiladores y rejillas.

Las medidas de recorte son las habituales de cada tipo: Ø22,5 para pulsadores, selectores y pilotos de 22 mm, 68×68 para instrumentos de 72×72 y 92×92 para los de 96×96. Las que llevan **\*** (ventiladores, pantallas, controladores…) son aproximadas: confírmalas en la ficha del fabricante.

**Guardar PDF…** guarda todas las hojas para imprimir. **Guardar DXF…** las guarda en un DXF en milímetros, una hoja al lado de otra, con capas separadas (contorno, taladros, cotas, texto…) para abrirlo en un programa de CAD o en la máquina de corte.

## Comprobaciones y temperatura
<!-- contexto: Comprobaciones -->
<!-- palabras: comprobaciones, errores, avisos, temperatura, calor, ventilador, ventilacion, reserva, llenado, solape, fondo -->
Se repasan solas con cada cambio:
- Aparatos solapados, fuera de la placa, sin carril o tapando canaletas.
- Fondo: aparatos que no caben con la puerta cerrada, o mandos de la puerta que chocan con lo de detrás.
- **Llenado de canaletas**: aviso por encima del 50 % y error por encima del 75 %.
- **Reserva de carril**: se recomienda dejar un 20 % libre para ampliaciones.
- Bornes con más de dos hilos y aparatos que faltan o sobran respecto al esquema.
- **Temperatura interior**: suma el calor de los aparatos y lo compara con lo que disipa la envolvente (superficie eficaz como en IEC 60890). Si se pasa, dice qué caudal de ventilador hace falta; al distribuir se elige uno normalizado.

Haz clic en un aviso con designación para ir al aparato.

## Envolvente
<!-- palabras: envolvente, armario, caja, medida, tamaño, ip, fondo, poliester, pie -->
Sin nada seleccionado, Propiedades muestra la envolvente: tipo (mural, de pie, poliéster), medida normalizada o a medida, **doble frente**, grado IP, temperatura ambiente, máxima interior y ventilador. `Redistribuir en esta medida` recoloca los aparatos sin cambiar la caja.

## Armarios de fabricante
<!-- palabras: armario, envolvente, gabinete, caja, fabricante, marca, rittal, ax, vx25, eaton, xeffect, cs, hoffman, nvent, concept, csd, schneider, crn, panelset, himel, abb, sr2, placa de montaje, dos hojas, zocalo -->
Sin nada seleccionado, en Propiedades (Envolvente) elige **Fabricante del armario**, luego la **Serie** y el **Modelo** (alto × ancho × fondo en mm). La placa de montaje, la puerta (una o dos hojas), el grado IP, el color y el zócalo de los armarios de pie toman las medidas del modelo, en la placa, la puerta, la Vista 3D y la lista de materiales.

| Fabricante | Serie | Tipo | Modelos |
|---|---|---|---|
| Rittal | AX | caja compacta mural, IP66/IP55 | 23 |
| Rittal | VX25 | armario de pie, IP55, 1 o 2 hojas | 15 |
| Eaton | xEffect CS | armario mural, IP66 (IP55 con 2 hojas) | 55 |
| nVent Hoffman | Concept CSD | armario mural, NEMA 4/12, IP66 | 46 |
| Schneider Electric | PanelSeT CRN (antes Himel CRN) | armario mural, IP66 | 13 |
| ABB | SR2 | armario mural, IP65 | 23 |

- **Elegir el más pequeño que sirva** prueba los modelos de la marca de menor a mayor y redistribuye los aparatos en el primero en que caben. Si ninguno alcanza, vuelve a las medidas genéricas.
- Con **Doble frente** solo valen armarios de pie de 500 mm de fondo o más (Rittal VX25).
- Si cambias a mano el ancho, el alto o el fondo, la envolvente pasa a ser **a medida** y la placa vuelve a ser la caja menos 25 mm por lado.
- Bajo el modelo se indica qué medidas son **oficiales** (leídas en la ficha o el catálogo del fabricante) y cuáles **supuestas**. En ABB la placa es supuesta (50 mm menos que la caja), porque el catálogo no da su medida útil. En Schneider, las cajas cuya ficha no se pudo leer llevan la medida que indica su referencia (alto, ancho y fondo), y la placa sale de la ficha oficial NSYMM.
- Con dos hojas, los mandos se colocan en la hoja izquierda, y las comprobaciones avisan si uno cae sobre la junta del centro.
- No hay logotipos ni modelos 3D del fabricante: el armario se dibuja con sus medidas y su color (RAL 7035, o ANSI 61 en Hoffman).

## Armario de doble frente
<!-- palabras: doble frente, doble cara, delantera, trasera, detras, espalda, dos placas, dos puertas, back to back -->
Un armario de doble frente tiene **dos placas de montaje espalda con espalda**, una que se ve desde delante y otra desde detrás, **cada una con su puerta**. Sirve para tableros grandes que no caben en una sola cara sin hacerse muy anchos.

- **En un tablero ya hecho**: sin nada seleccionado, marca **Doble frente** en Propiedades (Envolvente). Se elige un armario de doble frente y los aparatos se reparten: la alimentación y las protecciones delante, y el mando, los autómatas y las regletas detrás.
- **Sin redistribuir**: encima de la placa de montaje (y de la puerta) está la pestaña **Frontal**; pulsa `＋ Trasera` y se añade una placa trasera vacía, con sus canaletas y un carril, sin mover nada de la frontal.
- **Al importar un plano**: en la ventana que sale después de leerlo, marca **Doble frente**. Con **Importar plano PDF…** el programa ya lo propone cuando el plano lo dice o cuando a una sola cara el armario saldría de más de 1200 mm de ancho.
- **Ver y editar cada cara**: las pestañas **Frontal** y **Trasera** encima de la placa de montaje y de la puerta (con cuántos aparatos hay en cada una) cambian la cara que ves. La trasera se dibuja como la ve quien está detrás del armario. Lo que añadas (aparatos, carriles, canaletas) va a la cara que estás viendo.
- **Pasar un aparato a la otra cara**: clic derecho › `↻ Pasar a la cara trasera` (o frontal), o **Cara del armario** en sus Propiedades. Se pone en el primer hueco libre de esa cara.
- **Hilos entre caras**: pasan por el hueco entre las dos placas, por la esquina de arriba a la izquierda vista de frente. A su largo se suma medio fondo del armario más 10 cm.
- **Vista 3D**: gira el armario para ver la placa y la puerta traseras.
- La lista de materiales cuenta dos placas de montaje, y las comprobaciones (carriles, canaletas, choques) se hacen en cada cara por separado.


## ¿Por qué un aparato sale fuera de la placa, a la derecha?
<!-- palabras: fuera, derecha, no cabe, sin colocar -->
Al actualizar desde el esquema, lo nuevo se pone en el primer hueco libre del carril. Si no hay hueco, se deja a la derecha para que lo coloques tú: añade un carril, mueve otros aparatos o pulsa `⚙ Distribuir`.

## ¿Por qué no salen hilos de un aparato?
<!-- palabras: sin hilos, no cablea, manual, añadido a mano -->
Los hilos salen del esquema. Un aparato añadido a mano en el tablero no está en el esquema, así que no tiene conexiones: añádelo en **Instalaciones eléctricas** con la misma designación y pulsa `🔄 Actualizar desde el esquema`. Si el tablero viene de un plano PDF, enlaza el aparato con el suyo del plano (`🔗 Enlazar con el plano`).

## Librerías de fabricante
<!-- palabras: fabricante, marca, schneider, siemens, abb, allen bradley, rockwell, woodward, 505, protech, catalogo, referencia, libreria -->
Además de los aparatos genéricos hay librerías de **ABB**, **Allen-Bradley**, **Schneider Electric** y **Woodward**, con referencias comerciales y sus medidas. Los datos salen solo de las fichas gratuitas que publica cada fabricante en su web. No llevan logotipos: el aparato se dibuja como su tipo, pero con la medida real.

- **Añadir**: `🧩 Añadir aparato › Librería Woodward` (o la marca que quieras) y elige el modelo.
- **Cambiar un aparato que ya está**: mira [Cambiar un aparato por el que se usó de verdad](#tableros/cambiar-un-aparato-por-el-que-se-uso-de-verdad).
- **Medidas comprobadas o típicas**: debajo del modelo se indica si las medidas vienen de la ficha del fabricante (y de cuál) o si son típicas porque la ficha no las da. Las típicas hay que comprobarlas en el catálogo antes de taladrar.
- **Al importar un plano**: si la lista de materiales trae la referencia, se usa. Si el plano no la trae, el programa busca el texto que hay junto a cada designación: «1606-XLS» al lado de F2 la convierte en una fuente Allen-Bradley, y «PROTECH» junto a TPS-A, TPS-B y TPS-C los convierte en los tres módulos de un Woodward ProTech-TPS en la puerta. Si el plano nombra un controlador sin designación propia (por ejemplo «CONTROLADOR PRIMARIO 505D»), lo añade en la puerta. El informe de Comprobaciones dice qué aparatos asoció.
- **Woodward**: control 505 de turbinas de vapor (356×279×102 mm, montaje en panel, o en caja NEMA 4 de 508×508×193 mm), protección de sobrevelocidad ProTech-TPS (445 de ancho × 330 de alto × 159 mm, en una puerta de 610 mm), easYgen-3200 y easYgen-3000XT (282×216×96 mm, hueco 249×183 mm), Flex500, Vertex y los nodos de E/S RTCnet y LinkNet HT. Todos se ven en 3D con su frente (pantalla, teclado, tecla de paro y LEDs) y, por detrás de la puerta, la caja con sus bornes enchufables. Si el plano pone TPS-A, TPS-B y TPS-C, cada módulo muestra su parte del frente del ProTech-TPS.

## Panel de la librería (a la izquierda)

A la izquierda está siempre la **librería** completa, también en la Vista 3D: aparatos genéricos, aparatos de fabricante (los de serie, los .edz, los STEP y las piezas escaneadas) y cajas y armarios. El botón **📚 Librería** de la barra lo muestra u oculta.

- **Buscar**: escribe trozos de la marca, la referencia o lo que es («contactor», «LC1D», «Rittal 800»). No importan mayúsculas, acentos ni guiones.
- **Filtro**: todo, solo genéricos, solo de fabricante, solo armarios, o una marca.
- Abajo se ve el modelo en 3D con sus medidas y de dónde salen.
- **Poner en el tablero**: doble clic o el botón ➕. Va al primer hueco libre del carril (o de la puerta), en la cara que estás viendo.
- **Arrastrar**: suelta el aparato en la placa o en la puerta y se queda donde lo sueltes, ajustado al carril. Soltado en la Vista 3D, va al primer hueco libre.
- **Armarios**: «Usar este armario» (o arrastrarlo) cambia la caja; los aparatos no se mueven, pulsa «⚙ Distribuir» si quieres recolocarlos.
- Con un aparato seleccionado aparece **«Cambiar … por este»**: lo cambia por el modelo de fabricante elegido, con la misma designación, bornes, cables y sitio.
- **Importar .edz o STEP…** añade modelos a la lista.

## Cambiar un aparato por el que se usó de verdad

Con el tablero ya hecho puedes cambiar cualquier aparato por el modelo real que se montó:

1. **Clic derecho** sobre el aparato › **Cambiar por otro de la librería…** (también con **doble clic** o con el botón **🔍 Cambiar por otro de la librería…** de Propiedades).
2. Escribe en el buscador la marca, un trozo de la referencia o lo que es («LC1D», «fuente 24», «Woodward 505»…). Busca en todas las librerías: las que trae el programa, los paquetes .edz y modelos STEP importados y las piezas escaneadas. A la derecha ves el modelo 3D y sus medidas.
3. **Solo «tipo»** limita la lista al mismo tipo de aparato; quítalo para buscar en todo (por ejemplo, para poner un relé de una marca donde había un contactor genérico).
4. Pulsa **Cambiar** (o doble clic en el modelo).

El aparato **sigue siendo el mismo para el esquema**: conserva la designación (KM1), los bornes y todos sus cables, y se queda en su sitio del carril (en la puerta, centrado en el mismo taladro). Cambian la referencia, la descripción, las medidas, el calor y el modelo 3D. Si es más ancho y pisa a los de su derecha, se corren lo justo cuando caben; si no caben, la barra de estado lo avisa para que lo muevas o pulses **Redistribuir**. **Actualizar desde el esquema** respeta el cambio. **Ctrl+Z** lo deshace.

Si el modelo no está, pulsa **¿No está? Importar librería o modelo 3D…**: importas el .edz o el STEP del fabricante y vuelves al buscador.

## Paquetes .edz y modelos 3D
<!-- palabras: edz, eplan, data portal, 3d, modelo, obj, step, stp, zip, rockwell, abb, schneider, cad, importar libreria, paquete, inventario, pepperl, omron, advantech, controllogix, 1756, 1444, dynamix -->
Los modelos de fabricante pueden venir en **paquetes .edz**, el formato de las descargas de EPLAN Data Portal, o como **modelos 3D STEP** (.stp o .step, sueltos o dentro de un .zip), que es como los dan las webs de Rockwell, ABB, Schneider y la mayoría de fabricantes. **Archivo › Importar librería de fabricante (.edz, .stp, .step)…** los añade a la librería (puedes elegir varios a la vez). También puedes **arrastrar los archivos desde el Explorador de Windows**: si los sueltas sobre la placa o la puerta se importan y se colocan ahí mismo; en el resto de la ventana solo van a la librería. Quedan guardados y aparecen en `🧩 Añadir aparato › Librería <marca>`; los que traen modelo 3D llevan la marca **[3D]**.

- **Qué lee**: la referencia, la marca, la descripción, el ancho, el alto, el fondo y la potencia disipada (propiedades `P_ARTICLE_…` de EPLAN), y el modelo 3D si viene en .obj, .stl, STEP o dentro de la **macro de EPLAN** (.ema) de la pieza. Muchos paquetes de EPLAN solo traen datos y el símbolo del esquema, sin 3D: entonces el aparato se dibuja con su medida y el aspecto genérico de su tipo, y se avisa. Los paquetes grandes de EPLAN se guardan reducidos (solo fichas y mallas) para que la librería cargue rápido.
- **Modelos STEP**: se abren tal cual, sin convertirlos antes. Por cada modelo sale una ventana con la vista previa y la marca, la referencia y el tipo que el programa ha deducido; el giro se propone solo (la espalda plana va contra la placa, las piezas de color al frente). Si el aparato sale de espaldas o tumbado, corrígelo con **Darle la vuelta**, **Otro eje como frente** o **Girar 90°** antes de guardarlo. Las medidas salen del propio modelo. Los modelos muy detallados se simplifican para que la vista 3D vaya fluida, y se guardan como .edz (con el STEP original dentro) para que se carguen al momento la próxima vez.
- **Vista 3D**: un aparato con modelo 3D se dibuja con su forma (bornes, frente, pantalla, botones…) y con su medida real, en la placa o en la puerta.
- **Ya incluidos**: el programa trae 49 paquetes hechos a partir del inventario de materiales: ControlLogix 1756 (chasis A10, fuentes PA75/PA75R, L73, CN2R y módulos de E/S), Dynamix 1444, relés 700-HL, mandos 800H, interruptores ABB S200, barreras Pepperl+Fuchs, Omron K8AK-LS1, Weidmüller WAS5, Woodward (505D, easYgen-3200, easYgen-3000XT, ProTech-TPS, RTCnet, LinkNet HT, Flex500, Vertex), Advantech (monitor FPM-3191G y PC UNO-2484G), Bently Nevada 3300 XL, Panduit, nVent Hoffman, Precision Digital y USR IOT.
- **Medidas**: cada paquete dice de qué ficha salen. Los que no tienen medida en una ficha oficial (por ejemplo Flex500, Vertex o los mandos 800H) aparecen como «medidas típicas»: compruébalas antes de taladrar.
- **Dónde se guardan**: los importados se copian a `%AppData%\SimuladorMultiple\Librerias`. Para quitar uno, borra su .edz de esa carpeta y vuelve a abrir el programa.

## Descargar modelos 3D de los fabricantes
<!-- palabras: descargar, fabricantes, pagina, web, navegador, portal, schneider, siemens, abb, phoenix, weidmuller, rittal, eaton, woodward, hager, legrand, rockwell, wago, eplan data portal, traceparts, 3dfindit, step, descargas -->
**Archivo › Descargar modelos 3D de fabricantes…** (o el botón **🌐 Descargar de fabricantes…** debajo de la librería) abre una ventana con las páginas de descargas CAD de Schneider Electric, Siemens, ABB, Phoenix Contact, Weidmüller, Rittal, Eaton, Rockwell (Allen-Bradley), Woodward, Hager, Legrand y WAGO, y de los portales con muchas marcas (EPLAN Data Portal, TraceParts y 3Dfindit).

1. Pulsa **🌐 Abrir** en el fabricante. La página se abre en tu navegador de siempre, donde ya tienes tus sesiones iniciadas (🔑 = pide cuenta, casi siempre gratuita). Si antes escribes la referencia en **Buscar**, va directo a ella (o a una búsqueda en esa web).
2. Busca el aparato y descarga su modelo 3D en **STEP** (.stp/.step), el **paquete EPLAN (.edz)** o el .zip que lo trae dentro.
3. Mientras la ventana está abierta (y después, hasta cerrar el programa) se vigila la carpeta **Descargas**: en cuanto el archivo termina de bajar pasa solo a la librería. En los STEP sale la ventana de siempre para revisar marca (se propone la del fabricante que abriste), referencia y frente. Los .zip que no traen modelos (manuales, PDF) no se importan.

- **Otra carpeta**: si tu navegador guarda las descargas en otro sitio, usa **Cambiar carpeta…**. Desmarca la casilla para dejar de vigilar.
- **Importar lo descargado hoy** recoge los modelos de las últimas 24 horas que ya estaban en la carpeta (lo que había antes de abrir la ventana no se importa solo).
- **Otra página**: añade la web de cualquier otro fabricante (Finder, Omron, Lapp…) con su nombre y dirección; queda guardada.
- El programa no descarga nada por su cuenta: las descargas las haces tú en cada web, con sus condiciones de uso.

## Piezas escaneadas
<!-- palabras: escaneo, escaneada, lidar, iphone, móvil, modelo propio, pieza propia, usdz, obj -->
Un aparato que no está en ninguna librería se puede escanear con el móvil, arreglar en **Diseño 3D** (`Importar escaneo…`) y guardar con `Guardar como aparato…`. Queda en `%AppData%\SimuladorMultiple\Librerias` y aparece en `🧩 Añadir aparato › Librería <marca>` (por omisión «Mis piezas») con su medida y sus colores, en la placa o en la puerta.

## ¿Es el catálogo de algún fabricante?
<!-- palabras: generico, medidas tipicas -->
Los aparatos de la lista principal son genéricos, con medidas típicas para que el diseño sea realista. Para usar una marca, mira **Librerías de fabricante**, o escribe en cada aparato la referencia que uses: las medidas se pueden ajustar en Propiedades.
