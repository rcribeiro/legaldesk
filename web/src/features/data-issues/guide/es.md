# Pendientes de registro

Cuando el estudio migra del sistema anterior, **se traen todos los registros**, incluso los que tienen datos con problemas: un CPF/CNPJ inválido, una persona sin CPF/CNPJ, dos registros con el mismo CPF/CNPJ, un asunto cerrado sin fecha. Cada problema se convierte en un **pendiente de registro**. Queda en el registro, con el valor que tenía el sistema anterior, hasta que alguien lo resuelva — antes o después del cambio al nuevo LegalDesk.

## Dónde verlos

- **Administración › Pendientes de registro** (administradores del estudio): la lista completa, con la cantidad por tipo. Haz clic en un tipo para filtrar; usa las pestañas para ver los pendientes abiertos, resueltos o aceptados.
- **En el propio registro**: el cliente o el asunto muestra un aviso arriba, con lo que está mal y qué hacer.
- **En las listas de clientes y asuntos**: el filtro **Con pendientes** (en **Más filtros**) muestra solo los registros con pendientes abiertos.
- **En Inicio**: los administradores ven cuántos pendientes están abiertos.

## Resolver

1. Haz clic en **Abrir registro** (o abre el cliente o el asunto desde su lista).
2. Corrige el dato que indica el aviso y haz clic en **Guardar**. El pendiente se resuelve solo.

Casos especiales:

- **Posible duplicado**: si las dos personas son la misma, unifica los registros; si no, corrige el CPF/CNPJ de una de ellas.
- **Fecha de cierre estimada**: reabre el cliente y ciérralo de nuevo con la fecha correcta.

Si tu perfil no tiene el permiso **Ver CPF completos en pantalla**, el CPF que viene del sistema anterior se muestra enmascarado (`***.456.789-**`), aquí y en la exportación, y la lista no se puede filtrar ni ordenar por el valor en el sistema anterior. Es la protección de datos personales de la LGPD (Ley 13.709/2018); el CNPJ es un dato público de la empresa y se muestra siempre completo. En la lista, el CPF junto al nombre de la persona se muestra siempre enmascarado.

## Aceptar como está

Si el dato es correcto así (por ejemplo, un CNPJ antiguo de una empresa ya disuelta), un administrador puede hacer clic en **Aceptar como está** e indicar el motivo. El pendiente sale de la lista de abiertos y queda en el historial, con quién lo aceptó y por qué.

## Ordenar, filtrar y exportar

- **Ordenar:** haz clic en el título de una columna para ordenar de forma ascendente; vuelve a hacer clic para descendente y una vez más para volver al orden predeterminado. Con **Shift+clic**, la columna se suma como siguiente criterio (hasta tres) y un número junto a la flecha muestra el orden. Con el teclado: Tab hasta el título y Enter (Shift+Enter para sumar).
- **Filtro avanzado:** haz clic en **Filtro avanzado** y elige el campo, el operador (por ejemplo _contiene_, _es desde el_, _está entre_, _es_) y el valor. Con **Agregar condición** combinas varias: la lista muestra solo los registros que cumplen todas. En un campo con opciones, marca más de una para aceptar cualquiera. Luego haz clic en **Aplicar filtro**.
- Cada condición aparece como una etiqueta sobre la lista: haz clic en la × para quitarla, o en **Borrar filtros** para quitarlas todas.
- El orden y los filtros quedan en la dirección de la página. Guárdala en favoritos o envíala a un colega para abrir la misma lista.
- Recorre la lista con **Anterior** y **Siguiente**, en el pie; la posición (por ejemplo "11–20 de 70") muestra dónde estás, y **Por página** define cuántas filas tiene cada página. No hay salto a un número de página: para llegar a un pendiente, filtra por tipo o estado, u ordena por la columna que conoces.
- **Exportar** genera un archivo CSV de la lista (por ejemplo, para repartir el trabajo con el equipo), con los filtros y el orden actuales, que se abre en Excel. Hasta 10.000 filas el archivo se descarga al instante; si hay más, LegalDesk pregunta si quieres exportar en segundo plano, prepara el archivo mientras sigues trabajando y te avisa en la campana cuando está listo. Los archivos están en [Mis exportaciones](/exports). El máximo es 1.000.000 de filas, lo que una planilla puede abrir.

Por ejemplo, los pendientes cuyo valor en el sistema anterior contiene un texto: _Valor en el sistema anterior contiene …_.
