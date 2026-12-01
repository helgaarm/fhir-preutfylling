'use strict';
// One run in page memory. Never use browser storage or interpret source content as HTML.
window.FhirCallInspector = (() => {
  const dialog = document.getElementById('call-dialog');
  const open = document.getElementById('calls-open');
  const list = document.getElementById('call-list');
  const summary = document.getElementById('call-summary');
  function node(tag, text, className) {
    const item = document.createElement(tag);
    if (text !== undefined) item.textContent = text;
    if (className) item.className = className;
    return item;
  }
  function bodyText(body) {
    if (body === null || body === undefined) return 'Ingen kropp registrert.';
    if (!body.length) return 'Tom kropp.';
    try { return JSON.stringify(JSON.parse(body), null, 2); } catch { return body; }
  }
  function message(title, data) {
    const section = node('section', undefined, 'call-message');
    section.append(node('h4', title));
    if (!data) { section.append(node('p', 'Ingen HTTP-respons mottatt.')); return section; }
    const headers = node('pre', Object.entries(data.headers || {}).flatMap(([key, values]) =>
      values.map(value => `${key}: ${value}`)).join('\n') || 'Ingen headere registrert.');
    headers.tabIndex = 0;
    headers.setAttribute('aria-label', `${title}: headere`);
    const body = node('pre', bodyText(data.body));
    body.tabIndex = 0;
    body.setAttribute('aria-label', `${title}: kropp`);
    section.append(node('h5', 'Headere'), headers, node('h5', 'Kropp'), body);
    if (Object.keys(data.trailers || {}).length) {
      const trailers = node('pre', Object.entries(data.trailers).flatMap(([key, values]) =>
        values.map(value => `${key}: ${value}`)).join('\n'));
      trailers.tabIndex = 0;
      trailers.setAttribute('aria-label', `${title}: etterfølgende headere`);
      section.append(node('h5', 'Etterfølgende headere (trailers)'), trailers);
    }
    if (data.bodyTruncated) section.append(node('p', 'Kroppen er avkortet eller ufullstendig.', 'call-warning'));
    return section;
  }
  function clear() {
    if (dialog.open) dialog.close();
    list.replaceChildren();
    summary.textContent = '';
    open.disabled = true;
    open.textContent = 'Vis FHIR-kall';
  }
  function set(trace) {
    clear();
    if (!trace) return;
    open.disabled = false;
    open.textContent = `Vis FHIR-kall (${trace.totalCalls})`;
    summary.textContent = `${trace.totalCalls} HTTP-kall i denne preutfyllingen.`;
    if (trace.omittedCalls) summary.textContent += ` Detaljer for ${trace.omittedCalls} kall er utelatt på grunn av visningsgrensen.`;
    if (!trace.calls?.length) list.append(node('p', 'Ingen FHIR-kall ble gjort før behandlingen stoppet.'));
    for (const call of trace.calls || []) {
      const item = node('details', undefined, 'call-entry');
      let path = call.request.url;
      try { path = new URL(path).pathname; } catch { }
      const status = call.response ? `HTTP ${call.response.status}` : 'Ingen respons';
      item.append(node('summary', `${call.number}. ${call.request.method} ${path} · ${status} · ${call.durationMs} ms`));
      item.append(node('p', `Kilde: ${call.sourceId} · ${new Date(call.startedAt).toLocaleString('nb-NO')}`, 'call-meta'));
      item.append(node('p', call.request.url, 'call-url'));
      if (call.error) item.append(node('p', `Kallet stoppet: ${call.error}`, 'call-warning'));
      const messages = node('div', undefined, 'call-messages');
      messages.append(message('Forespørsel', call.request), message('Respons', call.response));
      item.append(messages);
      list.append(item);
    }
  }
  open.addEventListener('click', () => dialog.showModal());
  document.getElementById('calls-close').addEventListener('click', () => dialog.close());
  document.getElementById('calls-clear').addEventListener('click', () => { clear(); document.getElementById('inspect-calls').focus(); });
  window.addEventListener('pagehide', clear);
  return { clear, set };
})();
