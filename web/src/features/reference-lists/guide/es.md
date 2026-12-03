# Listas de referencia

En **Administración › Listas de referencia** están las listas que usan los registros: **oficinas**, **áreas de práctica** y sus **subáreas**, **grupos de práctica** y **grupos económicos**. Cada lista tiene su pestaña.

- **Oficina:** una sede del estudio (una sucursal), donde se llevan los asuntos y trabajan los profesionales.
- **Área de práctica:** el área del derecho de un asunto, como laboral o tributario. Cada área puede tener **subáreas**.
- **Grupo de práctica:** el equipo al que pertenece un profesional en un mes.
- **Grupo económico:** los clientes que forman parte del mismo grupo de empresas.

## Registrar un elemento

1. Elige la pestaña de la lista y haz clic en **Nuevo elemento**.
2. Ingresa el **nombre** en portugués y, si quieres, la **sigla**. Para una subárea, elige antes el **área de práctica** a la que pertenece; no cambia después.
3. Si tu estudio usa LegalDesk en inglés o español, ingresa también el **nombre en inglés** y el **nombre en español**. Quien usa el sistema en ese idioma ve ese nombre; si no lo hay, ve el nombre en portugués.
4. Haz clic en **Guardar**: la página lo confirma y muestra el elemento en la lista.

La sigla y el nombre no se repiten en la misma lista (mayúsculas y acentos no cuentan). Dos áreas distintas pueden tener subáreas con el mismo nombre.

## Ubicación de la oficina

Cada **oficina** tiene una **ubicación**: el país y, en Brasil, el **municipio** (de la lista del IBGE; el estado viene del municipio). La ubicación decide qué feriados valen para la oficina: los nacionales del país, los del estado, los del municipio, los de todo el estudio y los de la propia oficina; sin municipio, solo los nacionales y los de todo el estudio. Cambiar la ubicación se rechaza cuando cambiaría días de un período que el cierre de horas ya cerró.

Para indicarla, edita la oficina y elige el país, el estado y el municipio en **Ubicación**. La columna **Municipio** muestra dónde está cada oficina; el **Filtro avanzado** filtra por país y por el código IBGE del municipio. Activar o desactivar la oficina no cambia su ubicación.

En la migración, la ubicación viene de la ciudad de la oficina en LegalDesk 12. Cuando esa ciudad no corresponde a ningún municipio del IBGE, la oficina queda sin municipio y aparece en **Pendientes de registro** con la ciudad anterior, hasta que un administrador elija el municipio.

## Desactivar en lugar de eliminar

Los elementos no se eliminan, porque clientes, asuntos y profesionales apuntan a ellos. En el menú **Acciones** de cada fila, **Desactivar** quita el elemento de las opciones: no se puede volver a elegir, y los registros que ya lo tienen lo conservan. **Reactivar** lo devuelve.

## Buscar y filtrar

Busca por nombre o sigla, filtra por estado (activo o inactivo) y, en las subáreas, por área. El **Filtro avanzado** combina condiciones sobre la sigla, los nombres y el estado. Haz clic en el título de una columna para ordenar. **Exportar** descarga la lista con los filtros actuales en CSV. Recorre una lista larga con **Anterior** y **Siguiente**, en el pie; la posición ("26–50 de 80") muestra dónde estás.

## Quién puede

Todos los usuarios ven las listas. Registrar y cambiar elementos requiere un perfil que cambie configuraciones (de fábrica, **Administrador**).

En la migración desde LegalDesk 12, los elementos vienen de sus listas de oficinas, áreas y subáreas jurídicas, grupos jurídicos y grupos de empresas, con su sigla (o su código, si no hay sigla), su nombre y su estado. Los elementos con el mismo nombre quedan como estaban hasta que un administrador los renombre; el informe de migración muestra cuántos son. Un elemento que el administrador cambió después de la migración conserva esos cambios cuando la migración vuelve a ejecutarse.
