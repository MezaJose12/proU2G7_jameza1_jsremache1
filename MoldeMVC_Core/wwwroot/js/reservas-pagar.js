// Reservas/Pagar: "Revisar y pagar" valida en el cliente y abre la confirmacion; el servidor vuelve a validar todo.
(function () {
    var $form = $('#pagoSimuladoForm');
    var modalEl = document.getElementById('confirmarPagoModal');
    if (!$form.length || !modalEl) return;
    // El modal se mueve al <body> para que no quede atrapado bajo el backdrop
    // (.body-content tiene z-index propio); el boton Pagar sigue ligado al form por el atributo form.
    document.body.appendChild(modalEl);
    var modal = new bootstrap.Modal(modalEl);
    $('#abrirConfirmacion').on('click', function () {
        if ($form.valid && !$form.valid()) return;
        var digitos = ($('#Datos_NumeroTarjeta').val() || '').replace(/\D/g, '');
        var marca = $('.marca-tarjeta:checked').next('label').text();
        $('#tarjetaEnmascarada').text(digitos.length >= 4 ? (marca + ' **** ' + digitos.slice(-4)) : 'No seleccionada');
        modal.show();
    });
    // Evita doble envio del pago (el servidor tambien lo impide)
    $form.on('submit', function () {
        $('#confirmarPago').prop('disabled', true).text('Procesando...');
    });
})();
