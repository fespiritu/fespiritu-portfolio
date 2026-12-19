// "Demo for" chooser. Without JavaScript every project shows; with it, the choice filters the
// project cards and is kept in the URL (?track=sql or ?track=appsec) so a tailored link can be shared.
(function () {
  var labels = { sql: 'SQL Server and accessibility', appsec: 'application security triage' };
  var form = document.getElementById('track-form');
  var status = document.getElementById('track-status');
  var cards = document.querySelectorAll('[data-track]');
  if (!form || !status) return;

  function apply(track, announce) {
    if (!labels[track]) track = 'all';
    var shown = 0;
    cards.forEach(function (card) {
      var match = track === 'all' || card.getAttribute('data-track') === track;
      card.hidden = !match;
      if (match) shown++;
    });
    form.querySelector('input[value="' + track + '"]').checked = true;

    var url = new URL(window.location.href);
    if (track === 'all') url.searchParams.delete('track'); else url.searchParams.set('track', track);
    window.history.replaceState(null, '', url);

    if (announce) {
      status.textContent = track === 'all'
        ? 'Showing all ' + shown + ' projects.'
        : 'Showing ' + shown + (shown === 1 ? ' project' : ' projects') + ' for ' + labels[track] + '.';
    }
  }

  form.addEventListener('change', function (e) {
    if (e.target && e.target.name === 'track') apply(e.target.value, true);
  });

  apply(new URLSearchParams(window.location.search).get('track') || 'all', false);
})();
