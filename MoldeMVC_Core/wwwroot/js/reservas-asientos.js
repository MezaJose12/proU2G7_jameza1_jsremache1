// Reservas/Asientos: validacion de cliente, un asiento por pasajero en cada tramo (el servidor vuelve a validar).
// El numero de pasajeros llega desde la vista en el atributo data-max-asientos del formulario.
(function () {
    var $form = $('#formAsientos');
    if (!$form.length) return;
    var maximo = parseInt($form.data('max-asientos'), 10);
    $form.on('change', '.asiento-check', function () {
        var tramo = $(this).data('tramo');
        if ($('.asiento-check[data-tramo="' + tramo + '"]:checked').length > maximo) {
            this.checked = false;
            alert('Solo puede elegir ' + maximo + ' asiento(s) por tramo.');
        }
        $('#contador-' + tramo).text($('.asiento-check[data-tramo="' + tramo + '"]:checked').length);
    });
    $form.on('submit', function (e) {
        var ok = true;
        $('[id^=contador-]').each(function () { if (parseInt($(this).text(), 10) !== maximo) ok = false; });
        if (!ok) {
            e.preventDefault();
            alert('Elija ' + maximo + ' asiento(s) en cada tramo.');
        }
    });
})();
