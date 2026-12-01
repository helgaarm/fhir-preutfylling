"""Request inspector against the isolated synthetic app. No external sources or patient data."""
import json
import os
from pathlib import Path
from playwright.sync_api import sync_playwright, expect

BASE = os.environ['FHIR_TEST_BASE_URL']
with sync_playwright() as p:
    browser = p.chromium.launch(headless=True, channel=os.environ.get('PLAYWRIGHT_CHANNEL') or None)
    page = browser.new_page(viewport={'width': 1440, 'height': 1100})
    errors = []
    page.on('pageerror', lambda error: errors.append(str(error)))
    page.goto(BASE)
    expect(page.locator('#populate')).to_be_enabled()
    expect(page.locator('#inspect-calls')).not_to_be_checked()
    expect(page.locator('#calls-open')).to_be_disabled()
    page.locator('#inspect-calls').check()
    page.locator('#populate').click()
    expect(page.locator('#output-result')).to_be_visible()
    expect(page.locator('#calls-open')).to_have_text('Vis FHIR-kall (2)')
    page.locator('#calls-open').click()
    dialog = page.get_by_role('dialog', name='FHIR-kall', exact=True)
    expect(dialog).to_be_visible()
    expect(page.locator('#calls-close')).to_be_focused()
    expect(dialog.locator('.call-entry')).to_have_count(2)
    expect(dialog.locator('summary').nth(1)).to_contain_text('GET /demo/fhir/Observation')
    dialog.locator('summary').nth(1).click()
    expect(dialog).to_contain_text('Accept: application/fhir+json')
    expect(dialog).to_contain_text('Content-Type: application/fhir+json')
    expect(dialog).to_contain_text('18185-9')
    expect(dialog).to_contain_text('85354-9')
    expect(dialog).to_contain_text('"resourceType": "Bundle"')
    # Keyboard navigation, Escape and return focus use the native modal dialog.
    page.locator('#calls-close').press('Tab')
    expect(dialog.locator('summary').first).to_be_focused()
    page.keyboard.press('Escape')
    expect(dialog).not_to_be_visible()
    expect(page.locator('#calls-open')).to_be_focused()
    with page.expect_download() as download:
        page.locator('#download-envelope').click()
    exported = json.loads(Path(download.value.path()).read_text(encoding='utf-8'))
    assert exported['resourceType'] == 'Parameters' and 'trace' not in exported
    print('PASS: GET inspector, both headers/bodies, combined code query, keyboard modal, clean QR export')

    page.locator('#patient').fill('missing-synthetic')
    expect(page.locator('#calls-open')).to_be_disabled()
    expect(dialog.locator('.call-entry')).to_have_count(0)
    page.locator('#populate').click()
    expect(page.locator('#message')).to_contain_text('HTTP 404')
    expect(page.locator('#calls-open')).to_have_text('Vis FHIR-kall (1)')
    page.locator('#calls-open').click()
    dialog.locator('summary').click()
    expect(dialog).to_contain_text('HTTP 404')
    expect(dialog).to_contain_text('OperationOutcome')
    page.locator('#calls-clear').click()
    expect(dialog).not_to_be_visible()
    expect(page.locator('#calls-open')).to_be_disabled()
    expect(dialog.locator('.call-entry')).to_have_count(0)
    print('PASS: patient changes clear details; failed call remains inspectable; explicit clearing works')

    page.locator('#source').select_option('dhg-test')
    page.locator('#example').select_option('dhg')
    page.locator('#populate').click()
    expect(page.locator('#calls-open')).to_have_text('Vis FHIR-kall (4)')
    page.locator('#calls-open').click()
    expect(dialog.locator('.call-entry')).to_have_count(4)
    dialog.locator('summary').nth(1).click()
    expect(dialog).to_contain_text('POST /fhir/Observation/_search')
    expect(dialog).to_contain_text('application/x-www-form-urlencoded')
    expect(dialog).to_contain_text('patient.identifier=')
    page.set_viewport_size({'width': 390, 'height': 844})
    assert page.evaluate('document.querySelector("#call-dialog").scrollWidth <= document.querySelector("#call-dialog").clientWidth'), 'Modal overflow'
    screenshots = Path(os.environ.get('FHIR_SCREENSHOT_DIR', 'output/inspector-screenshots'))
    screenshots.mkdir(parents=True, exist_ok=True)
    page.screenshot(path=str(screenshots / 'call-inspector-mobile.png'))
    page.set_viewport_size({'width': 1440, 'height': 1100})
    page.screenshot(path=str(screenshots / 'call-inspector-desktop.png'))
    page.locator('#calls-close').click()
    page.reload()
    expect(page.locator('#calls-open')).to_be_disabled()
    expect(page.locator('#inspect-calls')).not_to_be_checked()
    print('PASS: POST forms and response content, mobile layout, no trace survives reload')

    # Untrusted upstream content must be text, including HTML-looking headers and error bodies.
    def injected(route):
        route.fulfill(status=502, content_type='application/json', body=json.dumps({
            'result': {'resourceType': 'OperationOutcome', 'issue': [{'diagnostics': 'synthetic failure'}]},
            'trace': {'totalCalls': 1, 'calls': [{'number': 1, 'sourceId': 'synthetic', 'durationMs': 1,
                'startedAt': '2026-12-02T00:00:00Z', 'request': {'method': 'GET', 'url': 'http://127.0.0.1/fhir/Observation', 'headers': {}},
                'response': {'status': 503, 'headers': {'X-Test': ['<img src=x onerror=alert(1)>']},
                             'body': '<script>window.inspectorXss=true</script>'}}]}}))
    page.route('**/api/populate/inspect', injected)
    page.locator('#inspect-calls').check()
    page.locator('#populate').click()
    expect(page.locator('#calls-open')).to_be_enabled()
    page.locator('#calls-open').click()
    dialog.locator('summary').click()
    expect(dialog).to_contain_text('<img src=x onerror=alert(1)>')
    expect(dialog).to_contain_text('<script>window.inspectorXss=true</script>')
    assert dialog.locator('img, script').count() == 0
    assert page.evaluate('window.inspectorXss === undefined')
    page.locator('#calls-close').click()
    page.unroute('**/api/populate/inspect', injected)
    pending = []
    page.route('**/api/populate/inspect', lambda route: pending.append(route))
    page.locator('#populate').click()
    expect(page.locator('#inspect-calls')).to_be_disabled()
    # Simulate a late response after input is changed by another UI action.
    page.evaluate("""() => {
        const input = document.getElementById('patient');
        input.value = 'changed-synthetic';
        input.dispatchEvent(new Event('input', { bubbles: true }));
    }""")
    assert pending
    injected(pending.pop())
    expect(page.locator('#inspect-calls')).to_be_enabled()
    expect(page.locator('#calls-open')).to_be_disabled()
    expect(dialog.locator('.call-entry')).to_have_count(0)
    print('PASS: stale inspected response cannot expose details for a previous patient')
    assert not errors, errors
    print('PASS: untrusted headers and response content are displayed as inert text; no JavaScript errors')
    browser.close()
