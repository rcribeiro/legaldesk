# Unificar registros

El sistema anterior permitía varios registros de persona con el mismo CPF/CNPJ (por ejemplo, la misma empresa como cliente y como pagadora). La migración **trae todos**, cada uno con el pendiente **Posible duplicado**. Esta pantalla los une en uno solo, cuando quieras — antes o después del cambio al nuevo LegalDesk.

## Cómo unificar

1. En **Pendientes de registro**, abre el menú **Acciones** de un posible duplicado y elige **Unificar registros** (o usa el botón del aviso del cliente).
2. La pantalla muestra lado a lado los registros con el mismo CPF/CNPJ: su código en el sistema anterior, los clientes de cada uno y en cuántos acuerdos de facturación es pagador.
3. Marca **Conservar este** en el registro que queda. Desmarca **Incluir en la unificación** si alguno no es la misma persona.
4. Para cada campo (nombre, nombre de fantasía, inscripciones, correo, teléfono), elige qué valor queda.
5. Revisa el resumen, marca **Entiendo que la unificación no se puede deshacer** y haz clic en **Unificar**.

## Qué sucede

- Los **clientes** de los registros unificados pasan a ser clientes del registro conservado.
- En los **acuerdos de facturación** en que eran pagadores, el pagador pasa a ser el registro conservado; si ambos pagaban el mismo acuerdo, los porcentajes se suman.
- Se conservan **todas las direcciones**, y también **todos los correos, teléfonos y redes sociales**. El correo y el teléfono que elijas pasan a ser los principales del registro que se conserva; sin elección, el principal de ese registro se mantiene. Un correo, teléfono o red social que el registro conservado ya tenía no queda repetido: el que vino del otro registro se archiva.
- Los pendientes de posible duplicado se resuelven. El historial guarda lo que vino de cada registro.
- La unificación **no se puede deshacer**. Solo quien tiene el permiso **Unificar personas duplicadas** puede unificar: por defecto, el Administrador y el Administrador de faturamento.
