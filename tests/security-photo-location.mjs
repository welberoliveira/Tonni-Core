import assert from "node:assert/strict";
import test from "node:test";
import { attachPhotoLocation } from "../src/Tonni.Web/wwwroot/js/photo-location.js";

class Control extends EventTarget {
    disabled = false;
    hidden = false;
    textContent = "";
    files = [];
    value = "";
    fire(type) { this.dispatchEvent(new Event(type)); }
}

function fixture(initial = null) {
    const input = new Control(), capture = new Control(), remove = new Control(), status = new Control(), hidden = new Control();
    const requests = [];
    const geolocation = { getCurrentPosition: (success, failure, options) => requests.push({ success, failure, options }) };
    const control = attachPhotoLocation({ input, capture, remove, status, hidden, geolocation, initial, hasSavedPhoto: () => !!initial });
    const select = () => { input.files = [{}]; input.fire("change"); };
    return { capture, remove, status, hidden, select, requests, control };
}

const synthetic = { coords: { latitude: -19.93, longitude: -43.94, accuracy: 12 }, timestamp: Date.UTC(2026, 0, 7, 13, 3) };

test("A localização depende de uma ação e fica separada da seleção da foto", () => {
    const form = fixture();
    assert.equal(form.capture.disabled, true);
    form.select();
    assert.equal(form.requests.length, 0);
    form.capture.fire("click");
    assert.equal(form.requests.length, 1);
    assert.equal(form.requests[0].options.maximumAge, 0);
    form.requests[0].failure({ code: 1 });
    assert.match(form.status.textContent, /não foi autorizada/);
    assert.equal(form.control.value(), null);
    assert.equal(form.capture.disabled, false);

    form.capture.fire("click");
    form.requests[1].success(synthetic);
    const expected = { latitude: -19.93, longitude: -43.94, recordedAt: "2026-01-07T13:03:00.000Z", accuracyMeters: 12 };
    assert.deepEqual(form.control.value(), expected);
    assert.deepEqual(JSON.parse(form.hidden.value), expected);
    assert.match(form.status.textContent, /10:03/);
    const reopened = fixture(expected);
    assert.deepEqual(reopened.control.value(), expected);
    assert.equal(reopened.requests.length, 0);
    reopened.remove.fire("click");
    assert.equal(reopened.control.value(), null);
    assert.equal(reopened.hidden.value, "");
});

test("Uma resposta antiga de localização não pode carimbar a foto que a substituiu", () => {
    const form = fixture();
    form.select();
    form.capture.fire("click");
    form.select();
    form.requests[0].success(synthetic);
    assert.equal(form.control.value(), null);
    form.capture.fire("click");
    form.requests[1].success({ ...synthetic, timestamp: 1e20 });
    assert.equal(form.control.value(), null);
    assert.match(form.status.textContent, /Não foi possível/);
});
