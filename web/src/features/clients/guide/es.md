# Clientes

Registra las personas y empresas que el estudio representa y factura. Cada cliente tiene un código, una etapa (Sospechoso, Prospecto o Cliente activo) y un estado (Vigente o Cerrado).

## Registrar un cliente

Solo los perfiles con el permiso **Registrar y modificar clientes** registran y modifican clientes; entre los perfiles del sistema, Faturista, Administrador de faturamento y Administrador. Los demás consultan los clientes, y **Nuevo cliente** no aparece para ellos.

1. En **Clientes**, haz clic en **Nuevo cliente**.
2. Elige el **tipo de persona** e ingresa el **CNPJ/CPF** (identificadores fiscales de Brasil), solo números. Desde julio de 2026 el CNPJ también puede tener letras. Con un CNPJ, **Buscar datos** completa la empresa con el registro de la Receita Federal; para un CPF no hay consulta pública, así que completa los datos tú mismo.
3. Completa la **razón social** (o el nombre, para persona física) y los demás datos.
4. Ingresa la **dirección principal** y haz clic en **Guardar**. El código se asigna automáticamente.

### Municipio de la dirección

Para una dirección en Brasil, elige el **estado (UF)** y empieza a escribir el **municipio**; luego elígelo de la lista (mayúsculas y acentos no importan). Es obligatorio porque las facturas y los impuestos brasileños identifican el lugar por su código del IBGE. **Buscar datos** lo completa con el registro de la Receita Federal. Para una dirección en el exterior, elige el **país** y escribe la ciudad y el estado, provincia o región.

Una dirección traída del sistema anterior cuya ciudad no se reconoció aparece con la pendencia **Municipio no reconocido**: elige el municipio de la lista y guarda.

Si el CNPJ/CPF ya está registrado, el sistema te avisará. Para registrar una **sucursal** de la misma empresa, usa la persona ya registrada.

## Correos electrónicos, teléfonos y redes sociales

Una persona puede tener varios **correos electrónicos**, **teléfonos** y **redes sociales**, además de varias direcciones. Cada uno puede tener una **etiqueta** corta, como "Cuentas por pagar" o "Personal", para saber para qué sirve.

- **Principal:** en cada tipo, uno es el principal. Es el correo y el teléfono que usa el cliente, y los filtros **Correo electrónico** y **Teléfono** de la lista los buscan. En el filtro de teléfono, escribe el número como quieras: solo cuentan los dígitos.
- **Son datos de la persona, no del cliente.** Si la misma persona también es profesional del estudio, el correo principal es el mismo en las dos pantallas: corregirlo aquí lo corrige allá.
- **Quitar archiva.** Un correo, teléfono o red social ya guardado nunca se elimina: **Archivar** lo saca de la pantalla, pero lo conserva. Haz clic en **Mostrar archivados** y en **Restaurar** para recuperarlo. Un elemento nuevo, que nunca se guardó, simplemente se quita. Los cambios se aplican cuando haces clic en **Guardar**.
- **Sin repetidos:** una persona no puede tener el mismo correo dos veces (mayúsculas y minúsculas dan igual), ni el mismo teléfono escrito de otra forma: "(11) 98765-4321" y "11 987654321" son el mismo número. Un teléfono tiene al menos 8 dígitos.
- **Teléfono:** elige el tipo (**Celular**, **Fijo**, **Fax** u **Otro**) y marca **WhatsApp** cuando el número lo usa.
- **Redes sociales:** pega la dirección del perfil y la red se reconoce sola (LinkedIn, Instagram, Facebook, X, YouTube, TikTok); cualquier otra dirección web queda como **Sitio web**. Para un @usuario, elige la red. Solo se aceptan direcciones web que empiezan con http:// o https:// como dirección del perfil.

La **dirección principal** también puede tener una etiqueta. Las direcciones siguen la misma regla: una dirección quitada se archiva, nunca se elimina.

El correo, el teléfono y la red social **principales** salen en la exportación de la lista solo para perfiles con el permiso **Exportar correo, teléfono y red social de la lista de clientes** (el Administrador y el Administrador de facturación ya lo tienen). Sin él, el archivo no tiene esas columnas, porque son datos personales (LGPD de Brasil, Ley 13.709/2018, art. 6, III: solo lo necesario para la finalidad). Una exportación en segundo plano vuelve a verificar el permiso al empezar y al descargar el archivo. Los medios de contacto archivados son visibles para todos los que ven el cliente.

## Socio responsable y grupo económico

- **Socio responsable:** el profesional que responde por el cliente y su facturación. Puede ser un socio activo, o un profesional activo marcado como **revisor**, como en LegalDesk 12. Los asuntos nuevos del cliente empiezan con ese socio, y puedes cambiarlo en el asunto.
- **Grupo económico:** el grupo de empresas al que pertenece el cliente. El administrador del estudio mantiene los grupos en **Administración › Listas de referencia**.

El cliente conserva el socio y el grupo cuando el profesional luego deja el estudio o deja de ser socio, o cuando el grupo se desactiva; para elegirlos de nuevo, deben estar activos. Los dos campos son opcionales; el estudio puede volverlos obligatorios en el diseño de la pantalla.

En la lista, filtra por **Socio responsable** y **Grupo económico** en el **Filtro avanzado**; la lista ordena por el nombre del grupo económico. La exportación incluye ambos.

## Buscar un cliente

Busca por nombre, nombre comercial, código o CNPJ/CPF. Filtra por estado.

## Cerrar o reabrir

Abre el cliente y haz clic en **Cerrar** (o **Reabrir**). El motivo es obligatorio y queda en el historial, con quién y cuándo. Un cliente con asuntos en curso solo puede cerrarse después de cerrar esos asuntos.

## Campos del estudio

El administrador del estudio define los campos personalizados y el diseño de la pantalla en **Configuración**. Los campos pueden mostrarse, volverse obligatorios o de solo lectura según reglas (por ejemplo, solo para personas jurídicas).

## Facturación electrónica LEDES

En la pantalla de un cliente ya guardado, la sección **Facturación electrónica LEDES** la activa para el cliente: marca **¿Usa facturación electrónica LEDES?**, elige el **conjunto de códigos**, el **formato LEDES** y los **códigos obligatorios** (tarea y actividad, por defecto). Desde entonces, quien registra horas en los asuntos del cliente elige esos códigos. La sección aparece para quien ve los acuerdos de facturación o gestiona la facturación electrónica LEDES; solo los perfiles con el permiso **Gestionar los códigos LEDES y la facturación electrónica LEDES de los clientes** la cambian; cambiarla nunca altera las horas ya registradas. Los códigos están en [Administración › Códigos LEDES](/ebilling/code-sets).

## Anticipación de las cuotas del fijo

En la ficha de un cliente ya guardado, **Anticipación de las cuotas del fijo** indica cuántos días antes del vencimiento las cuotas de honorario fijo del cliente entran en la prefactura, en reales y en moneda extranjera. En blanco rige la anticipación del estudio, de Configuración › Honorario fijo. Quien cambia los acuerdos de facturación la cambia; los valores propios de cada cliente en SISJURI se trajeron.

## Condiciones de pago

En **Condiciones de pago**, define cómo se calcula el vencimiento de las facturas del cliente: días después de la emisión y, si quieres, días del mes o de la semana. Se copian a cada nuevo acuerdo de facturación del cliente; cambiarlas aquí no cambia los acuerdos existentes. Sin condiciones, vale el vencimiento estándar del estudio. Consulta la guía de Acuerdos de facturación para los detalles.

En **Días para vencer sin condiciones**, indica, si el cliente los tiene, cuántos días después de la emisión vencen sus facturas sin condiciones de pago: **en reales** y **en moneda extranjera**; la moneda de la factura elige cuál vale. En blanco, vale el estándar del estudio (Configuración › Facturas). En un estudio que usaba SISJURI, vinieron de los vencimientos sugeridos propios del cliente.

## Ordenar, filtrar y exportar

- **Ordenar:** haz clic en el título de una columna para ordenar de forma ascendente; vuelve a hacer clic para descendente y una vez más para volver al orden predeterminado. Con **Shift+clic**, la columna se suma como siguiente criterio (hasta tres) y un número junto a la flecha muestra el orden. Con el teclado: Tab hasta el título y Enter (Shift+Enter para sumar).
- **Filtro avanzado:** haz clic en **Filtro avanzado** y elige el campo, el operador (por ejemplo _contiene_, _es desde el_, _está entre_, _es_) y el valor. Con **Agregar condición** combinas varias: la lista muestra solo los registros que cumplen todas. En un campo con opciones, marca más de una para aceptar cualquiera. Luego haz clic en **Aplicar filtro**.
- Cada condición aparece como una etiqueta sobre la lista: haz clic en la × para quitarla, o en **Borrar filtros** para quitarlas todas.
- El orden y los filtros quedan en la dirección de la página. Guárdala en favoritos o envíala a un colega para abrir la misma lista.
- Recorre la lista con **Anterior** y **Siguiente**, en el pie; la posición (por ejemplo "11–20 de 70") muestra dónde estás, y **Por página** define cuántas filas tiene cada página. No hay salto a un número de página: para llegar a un registro, busca, filtra u ordena por la columna que conoces.
- **Exportar** genera un archivo CSV de la lista, con los filtros y el orden actuales, que se abre en Excel. Hasta 10.000 filas el archivo se descarga al instante; si hay más, LegalDesk pregunta si quieres exportar en segundo plano, prepara el archivo mientras sigues trabajando y te avisa en la campana cuando está listo. Los archivos están en [Mis exportaciones](/exports). El máximo es 1.000.000 de filas, lo que una planilla puede abrir.

Por ejemplo, los clientes abiertos en 2024 en la etapa Prospecto: _Fecha de apertura está entre 01/01/2024 y 31/12/2024_ y _Etapa es Prospecto_.

El **CPF completo** es un permiso (LGPD de Brasil). En pantalla, en la lista, en la ficha del cliente y al elegir personas y pagadores, el CPF aparece enmascarado (`***.456.789-**`) para quien no tiene el permiso "Ver CPF completos en pantalla" (entre los perfiles listos: Administrador, Faturista, Administrador de faturamento y Administrador financeiro, y todo perfil que registra clientes); sin él tampoco puedes buscar, filtrar ni ordenar por CPF. Al guardar un cliente con el CPF enmascarado, se conserva el CPF registrado. En la exportación, el CPF aparece enmascarado para quien no tiene el permiso "Exportar CPF completos de la lista de clientes" (Administrador, Faturista, Administrador de faturamento y Administrador financiero, que emiten facturas y cobran). El CNPJ nunca se enmascara: es un dato público de la empresa. Quien tiene el permiso de CPF completo exporta el CPF entero, y eso queda registrado en la exportación.
