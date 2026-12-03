# Feriados del estudio

En **Administración › Feriados del estudio**, los administradores registran los días en que el estudio no trabaja. Junto con los sábados y domingos, los feriados definen los **días hábiles** del estudio: de lunes a viernes, menos los feriados. El **cierre de horas** cuenta días hábiles en la tolerancia y en el cierre móvil. Por ejemplo, si el 1 de enero es feriado un viernes y el cierre mensual tiene una tolerancia de 1 día hábil, diciembre cierra recién el lunes siguiente.

Cambiar los feriados cambia los días hábiles de ahí en adelante: un período del cierre que todavía no cerró puede cerrar un día antes o después. Para que los períodos cerrados nunca se reabran, con el cierre activo **no se puede agregar, cambiar ni eliminar un feriado hasta el día del último cierre**, ni un feriado anual que reabriría días cerrados; la pantalla indica hasta qué día.

## Registrar un feriado

1. Haz clic en **Nuevo feriado**.
2. Ingresa la **fecha** y el **nombre**, por ejemplo _Aniversario de la ciudad_.
3. Marca **Se repite cada año** para un feriado de fecha fija, como el 25/12 o el 1/05: vale cada año en el mismo día y mes. Déjalo sin marcar para un feriado de una sola fecha, como Carnaval, Corpus Christi o un día puente que decida el estudio.
4. Haz clic en **Guardar**: la pantalla lo confirma y muestra el feriado en su año.

Un feriado anual el 29/02 solo cuenta en los años bisiestos. No se pueden registrar dos feriados el mismo día con el mismo alcance: ni dos fechas iguales, ni un feriado de una sola fecha en el día y mes de un feriado del mismo alcance que se repite cada año (por ejemplo, otro feriado el 11/08/2026 cuando el Día del Abogado, 11/08, ya se repite), ni un feriado que se repite cada año en un día y mes que ya tiene, en el mismo alcance, un feriado de una sola fecha de este año o de años siguientes (elimínalo antes). Los feriados de una sola fecha de años pasados no impiden nada: son historial. La pantalla indica qué feriado ya ocupa ese día. Cambiar solo el nombre de un feriado siempre es posible. En la migración, un feriado de una sola fecha en el día de un feriado anual se mantiene y aparece en el informe de la migración.

## Dónde vale el feriado

Cada feriado tiene un **alcance**:

- **Todo el estudio:** vale para todas las oficinas (por ejemplo, un receso que decidió el estudio).
- **Nacional:** vale para todas las oficinas en Brasil. Los feriados nacionales son los de la ley: 1/01, 21/04, 1/05, 7/09, 12/10, 2/11, 15/11, 20/11 y 25/12 (Ley 662/1949 con la redacción de la Ley 10.607/2002; Ley 6.802/1980; Ley 14.759/2023, desde 2024).
- **Estatal:** vale para las oficinas de un estado, como el 9 de julio en São Paulo (Ley estatal 9.497/1997).
- **Municipal:** vale para las oficinas de un municipio. Por la Ley 9.093/1995, los municipios declaran hasta cuatro feriados religiosos, incluido el Viernes Santo.
- **De la oficina:** vale solo para una oficina.

Carnaval, Miércoles de Ceniza y Corpus Christi no son feriados por ley federal: regístralos como feriados de todo el estudio, estatales o municipales según el estudio descanse esos días.

Cada oficina tiene su calendario: los feriados de todo el estudio, los nacionales, los del estado y del municipio de la oficina (su **ubicación** en Listas de referencia) y los suyos. En **Calendario de la oficina**, elige una oficina para ver todos los feriados que valen para ella; las pestañas filtran por alcance, con la cantidad de cada uno. Dos feriados de alcances distintos pueden caer el mismo día (por ejemplo, la Navidad nacional y una copia antigua de la oficina); el día cuenta una sola vez.

Un feriado puede ser de **medio día**: ingresa las **horas sin actividad** (por ejemplo, 4). El día sigue cerrado para el cierre de horas, pero la meta de horas del día es la jornada menos esas horas. **Cuenta para plazos** registra que, aunque no haya actividad, el día sigue contando para plazos procesales. El **código** es opcional, para integración con otros sistemas.

## Consultar, cambiar y eliminar

La lista muestra un año a la vez, con el día de la semana de cada feriado; usa las flechas para cambiar de año. Los feriados que se repiten aparecen en todos los años. En el menú **Acciones** de cada fila, **Editar** abre el feriado en el formulario y **Eliminar** pide confirmación. Al eliminar un feriado, el día vuelve a ser hábil si cae de lunes a viernes.

## Importar los feriados de un año

**Importar feriados** muestra, para el año elegido, lo que se puede agregar de una vez:

- los **feriados nacionales** fijados por ley, ya marcados;
- **Carnaval** (lunes y martes), **Miércoles de Ceniza**, **Viernes Santo** y **Corpus Christi**, también marcados: solo son feriados donde una ley estatal o municipal lo dice (el Viernes Santo es feriado religioso municipal por la Ley 9.093/1995), pero la mayoría de los estudios no trabaja esos días; desmarca los que el estudio no observa;
- los feriados estatales y municipales conocidos de los lugares de tus oficinas, con la ley de cada uno (por ejemplo, el 9 de julio en São Paulo);
- las líneas de un **archivo CSV**, si envías uno (hasta 1 MB), con las columnas `date`, `name`, `scope`, `uf`, `municipality_code`, `office_code`, `every_year`, `hours_off` y `counts_for_deadlines`.

Haz clic en **Ver lo que se importará**: cada línea dice si es **Nueva**, si **Ya está registrada** o por qué sería **Rechazada** (por ejemplo, un día que el cierre ya cerró). Luego haz clic en **Importar marcados**: cada feriado se guarda con las mismas reglas que uno escrito, y la pantalla dice cuántos entraron. LegalDesk no busca feriados en internet.

Cada año, desde el 1 de noviembre, si los feriados nacionales del año siguiente todavía no están registrados, los administradores reciben un aviso con el enlace para importarlos. En **Configuración › Feriados** puedes pedir que LegalDesk los agregue solo.

## Quién puede

Todos los usuarios consultan los feriados. Registrarlos, cambiarlos y eliminarlos requiere un perfil con permiso para cambiar la configuración (por defecto, **Administrador**).

En la migración desde LegalDesk 12, los feriados vienen de su lista de feriados: los que no tienen año se repiten cada año; los de una oficina siguen siendo solo de esa oficina, y los sin oficina valen para todo el estudio; la cantidad de horas pasa a ser las horas sin actividad de un feriado de medio día, y se mantienen "cuenta para plazos" y el código.

El cierre de horas y la meta de horas de cada profesional cuentan los feriados de la oficina en la que estaba ese mes: los de todo el estudio, los nacionales, los del estado y del municipio de la oficina (mira su ubicación en Listas de referencia) y los de la propia oficina.
