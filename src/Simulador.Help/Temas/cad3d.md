<!-- modulo: cad3d -->
<!-- orden: 60 -->
# Diseño 3D

Diseña piezas para imprimir en 3D. Cada pieza es una lista de **operaciones** en orden (caja, cilindro, esfera, extrusión de un boceto, revolución, redondeo, chaflán, repetición, simetría, texto…) que suman, restan o intersecan. Puedes cambiar cualquier operación más tarde y la pieza se recalcula. Al final exportas a STL o 3MF para el programa de tu impresora.

> Para empezar: **Archivo › Ejemplos** abre piezas ya hechas (cajas, soporte en L, engranaje, maceta, separador, atril) que puedes cambiar e imprimir.

## Crear una pieza
<!-- palabras: pieza, operacion, caja, cilindro, esfera, sumar, restar, agujero, interseccion, historial, propiedades -->
1. **Archivo › Nuevo** empieza un diseño; `Añadir pieza` crea otra pieza dentro del mismo diseño.
2. Añade operaciones con los botones: `Caja`, `Caja redondeada`, `Cilindro o cono`, `Esfera`, `Agujero` (un cilindro que resta material), `Extrusión`, revolución…
3. Selecciona una operación en **Operaciones (en orden)** y cambia a la derecha sus medidas (en mm), su posición y si **suma**, **resta** o **interseca**.
4. Ordena con subir y bajar en el historial, `Duplicar` copia y `Eliminar` borra.

Vistas rápidas: `Frente`, `Lado`, `Arriba`, `Iso`, `Encuadrar` y `Acercar a la pieza` (también en el menú **Ver**). Ratón: izquierdo gira, derecho desplaza, rueda acerca.

## Plano de trabajo y escala
<!-- contexto: Plano de trabajo -->
<!-- palabras: plano, tablero, escala, medida, rejilla, cuadro, milimetro, centimetro, cama, impresora, a4, proporcion, encuadrar, acercar -->
El tablero de fondo es el **plano de trabajo**: una rejilla centrada en el origen con su medida escrita en los bordes (en ámbar) y, abajo a la izquierda, la escala: «cada cuadro 1 cm (10 mm)». Las piezas se miden siempre en **milímetros** (10 mm = 1 cm), así que el plano sirve para ver de un vistazo cuánto ocupa la pieza.

Pulsa el botón `📐 Plano…` de la barra (o **Ver › Plano de trabajo y escala…**) para elegir:
- **Medida**: camas de impresora habituales (220 × 220, 250 × 210, 256 × 256, 300 × 300…), hoja A4 o A3, o el ancho y fondo que quieras en mm.
- **Cada cuadro de la rejilla mide**: 0,5 mm, 1 mm, 2 mm, 5 mm, 1 cm, 2 cm, 5 cm o 10 cm. Es también el paso de las flechas de **Posición** de las operaciones.
- **Agrandar el plano si la pieza no cabe**: si la pieza se sale, el plano crece (nunca se encoge la pieza) y el botón dice «agrandado».

La medida del plano se guarda en el archivo `.cad3d` y no se exporta. Al abrir un diseño la vista encuadra el plano y las piezas en primer plano. `Encuadrar` vuelve a esa vista; `Acercar a la pieza` llena la vista solo con la pieza, para ver de cerca una pieza pequeña.

## Dibujar un boceto (perfil 2D)
<!-- palabras: boceto, sketch, perfil, extrusion, revolucion, puntos, cotas, arco, redondear esquina, rejilla, poligono, circulo, rectangulo -->
Las operaciones **Extrusión** (perfil 2D libre extruido) y de revolución (perfil girado alrededor de Z) usan un boceto. Pulsa `Editar boceto…`:
- Añade, mueve y borra puntos en la rejilla (`Ajustar a rejilla`). `F` encuadra.
- En **Puntos y cotas (mm)** escribes la longitud exacta de cada tramo.
- Arrastra el cuadradito central de un tramo para convertirlo en **arco**, o escribe su radio. `Redondear esquina` mete un arco tangente en el punto elegido.
- `Rectángulo`, `Polígono` y `Círculo` reemplazan el boceto por una forma hecha.

El editor avisa si el perfil se cruza o no tiene área.

## Reglas del boceto
<!-- palabras: reglas, restricciones, constraints, horizontal, vertical, paralelo, perpendicular, igual, cota fija, punto fijo -->
En **Reglas** puedes fijar que un tramo sea horizontal o vertical, que dos tramos sean paralelos, perpendiculares o de igual longitud, o fijar una cota o un punto. Al mover puntos, el programa mueve lo mínimo para que se sigan cumpliendo. Si una regla choca con las demás, te lo dice y no la pone.

## Redondeos, chaflanes, repeticiones y simetría
<!-- palabras: redondeo, fillet, chaflan, repetir, patron, matriz, array, circular, simetria, espejo -->
- **Redondeo** y **Chaflán** suavizan las aristas de lo anterior (necesitan el motor OpenCASCADE, que va incluido).
- **Repetición**: repite las últimas operaciones en fila, en rejilla o en círculo. Cada copia suma o resta como su original.
- **Simetría**: añade la imagen en espejo de lo anterior respecto a X, Y o Z.

## Texto en relieve o grabado
<!-- palabras: texto, letras, grabar, relieve, nombre, fuente, logo -->
La operación de texto escribe letras con una fuente de Windows. Elige la altura de las mayúsculas en mm, negrita y alineación. En modo **Hueco** las letras se graban; si no, salen en relieve.

## Caja para una placa electrónica
<!-- palabras: caja, carcasa, encapsulado, placa, pcb, tapa, postes, conectores, ventilacion -->
- `Caja para placa…` abre un `.placa` de **Circuitos y PCB** y crea una caja a su medida, con postes en los taladros de montaje y huecos en las paredes para los conectores.
- `Caja con tapa…` crea un encapsulado con tapa con reborde, postes y ventilación a partir de las medidas interiores que elijas.

## Piezas escaneadas con el móvil
<!-- palabras: escaneo, escanear, escaner, lidar, iphone, polycam, scaniverse, 3d scanner app, kiri, fotogrametria, usdz, obj, ply, glb, gltf, malla, reparar, arreglar, nube de puntos -->
`Importar escaneo…` (o **Archivo › Importar escaneo 3D…**) trae una pieza escaneada con el móvil: con tu app **Escáner 3D**, Polycam, Scaniverse, 3d Scanner App, KIRI Engine u otra. Lee **USDZ**, **OBJ** (con su .mtl y textura), **GLB/glTF**, **PLY** y **STL**. Pasa solo de metros a milímetros y pone Z hacia arriba.

- **Qué archivo usar**: el del modo **Objeto** (modelo.usdz, con textura) es el mejor para piezas pequeñas. El de modo **Espacio** (malla.obj o malla.stl) sirve, pero no tiene color y suele traer la mesa. El `nube_puntos.ply` son solo puntos, no una superficie: no vale.
- **Arreglarla**: en el panel de la derecha. *Cortar la base* quita la mesa o el suelo y deja la base plana; *Quitar trozos sueltos* borra el polvo y los objetos de alrededor; *Tapar agujeros* cierra la pieza; *Triángulos como mucho* la simplifica; *Suavizado* quita el ruido; *Enderezar en planta* gira para que el lado largo vaya según X; *Medida real* la escala a lo que mide de verdad (mídela con el calibre y escribe una medida). Con *Rotación* la colocas de pie o tumbada.
- **Abajo, en la barra de estado**, sale lo que hizo: triángulos, medida en mm, agujeros tapados y si quedó cerrada.
- **Combinarla**: puedes añadirle un agujero u otras formas; se calcula con mallas, así que no se puede exportar a STEP (sí a STL y 3MF para imprimir).
- **Usarla en un tablero**: `Guardar como aparato…` la guarda en la librería de **Tableros eléctricos** con su marca, referencia, tipo y la cara que se apoya en la placa (la de abajo o la de atrás). Aparece al momento en `🧩 Añadir aparato › Librería <marca>` con su forma y sus colores.
- **Pasar el archivo del iPhone al PC**: en la app, *Compartir* → iCloud Drive, correo o AirDrop; o con el cable desde la app *Dispositivos Apple* / iTunes de Windows, en *Archivos*.

## Abrir modelos 3D: EDZ, STEP, ZIP, EMA, OBJ, STL…
<!-- palabras: edz, eplan, data portal, paquete, librería, libreria, fabricante, modelo 3d, aparato, tablero, abrir, step, stp, zip, ema, macro, arrastrar, soltar, obj, stl, glb, usdz, solidworks, sldprt -->
`Abrir modelo 3D…` (o **Archivo › Importar modelos 3D…**, o **Archivo › Abrir…**) añade al diseño el modelo de uno o varios archivos. También puedes **arrastrarlos desde el Explorador de Windows** a la ventana (archivos sueltos o una carpeta entera). Salen en fila, uno por pieza.

- **Paquetes .edz**: los de **EPLAN Data Portal** y los de la librería de **Tableros eléctricos**. Si traen malla (OBJ, STL, PLY, GLB, USDZ) se abre esa; si traen STEP, con OpenCASCADE; si solo traen **macros de EPLAN (.ema)**, se abre el modelo 3D que va dentro de la macro, con sus colores.
- **STEP** (`.stp`, `.step`) y **.zip** del fabricante (también un .zip dentro de otro, como los de Rockwell): se abren con OpenCASCADE.
- **Macros de EPLAN sueltas** (`.ema`) y **mallas** (OBJ, STL, PLY, GLB, USDZ).
- **Lo que no se puede abrir** y por qué sale en la barra de abajo: paquetes que solo traen datos de piezas o macros con el símbolo del esquema (sin 3D; sirven para la librería de Tableros), y archivos nativos de otros programas (SolidWorks `.sldprt`, Inventor `.ipt`, CATIA…), que son de formato cerrado: expórtalos en STEP.
- Un paquete con muchísimos modelos (p. ej. los de SICK) abre los 24 primeros; para elegir entre todos, impórtalo en Tableros eléctricos, que tiene buscador.
- **Editarlos**: en el panel de la derecha puedes escalarlos, recortarlos o girarlos, y añadir agujeros u otras formas. Luego exporta a STL/3MF para imprimir o vuelve a guardarlo con `Guardar como aparato…` (cara de apoyo: la de atrás).
- Si OpenCASCADE no funciona en el equipo (la vista se quedaría en «Calculando…»), el programa cambia solo al motor de mallas y lo dice abajo; así se puede seguir diseñando, aunque los STEP no se abren.

## Exportar para imprimir: STL, 3MF y STEP
<!-- palabras: exportar, stl, 3mf, step, imprimir, impresora 3d, cura, prusaslicer, bambu, laminador, slicer, freecad -->
Están en el menú **Archivo**:

- `Exportar STL…`: el formato que acepta cualquier laminador (Cura, PrusaSlicer, Bambu Studio…). Junta todas las piezas visibles.
- `Exportar 3MF…`: cada pieza va como un objeto separado y con su color.
- `Exportar STEP…`: geometría exacta para otros programas CAD (FreeCAD, Fusion, SolidWorks). `Importar STEP…` añade un modelo STEP a la pieza, por ejemplo modelos 3D de componentes de KiCad.

El diseño se guarda como `.cad3d` y se puede reabrir y cambiar.

## ¿Por qué no aparece el agujero?
<!-- palabras: agujero no se ve, restar no funciona, hueco -->
Una operación que resta solo quita material de lo que está **antes** en la lista. Sube el agujero por debajo de la caja en **Operaciones (en orden)**, y comprueba que esté dentro de la pieza (mira sus posiciones X, Y, Z).

## ¿Por qué no puedo redondear o exportar STEP?
<!-- palabras: opencascade, necesita, no disponible, error redondeo -->
Redondeo, chaflán, revolución y STEP necesitan el motor exacto OpenCASCADE. La versión instalada lo trae; si falta, el programa sigue funcionando con un motor más sencillo y esas operaciones quedan desactivadas. Reinstalar la última versión lo resuelve.

## ¿La vista 3D se ve en negro o va lenta?
<!-- palabras: negro, opengl, tarjeta grafica, lento, no se ve -->
El visor usa OpenGL. Si la tarjeta gráfica no responde en unos segundos, el programa cambia solo a un visor por software, más lento pero que funciona en cualquier equipo. Actualizar el controlador de la tarjeta gráfica suele ayudar.
