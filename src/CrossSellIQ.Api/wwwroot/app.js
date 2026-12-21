"use strict";

const byId = id => document.getElementById(id);
const customerInput = byId("customer-id");
const examples = byId("examples");
const limit = byId("limit");
const assistant = byId("assistant");
const conversation = byId("conversation");
const message = byId("agent-message");
const customerPattern = /^[0-9a-f]{64}$/;
let mode = "personalized";
let level = "category";
let customers = [];
let current = null;
let pending;
let chatRequest;
byId("history-section").open = !matchMedia("(max-width: 820px)").matches;
for (const option of limit.options) option.hidden = Number(option.value) > 5;

// Only local markup and paths are used for icons. API values are always plain text.
function element(tag, text, className) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
}

function status(id, text) {
    const node = byId(id);
    node.textContent = text;
    node.hidden = !text;
}

function shortId(id) {
    return `${id.slice(0, 7)}…${id.slice(-5)}`;
}

function customerId() {
    return customerInput.value.trim().toLowerCase();
}

async function request(path, signal, body) {
    const options = { signal, headers: { Accept: "application/json" } };
    if (body) {
        options.method = "POST";
        options.headers["Content-Type"] = "application/json";
        options.body = JSON.stringify(body);
    }
    const response = await fetch(path, options);
    if (response.status === 413) throw new Error("Your request is too large. Shorten your message and try again.");
    if (response.status === 429) throw new Error("Too many questions. Please try again in a minute.");
    const data = await response.json().catch(() => null);
    if (!response.ok || data == null) {
        throw new Error(data?.detail || data?.title || "Could not load data. Please try again later.");
    }
    return data;
}

function setError(text) {
    customerInput.setAttribute("aria-invalid", String(Boolean(text)));
    status("customer-id-error", text);
}

function clearResults() {
    pending?.abort();
    pending = null;
    current = null;
    byId("results-content").hidden = true;
    byId("history-section").hidden = true;
    byId("type-count").textContent = "";
    byId("product-count").textContent = "";
    byId("submit-button").disabled = false;
    byId("results").removeAttribute("aria-busy");
    status("results-error", "");
    status("results-status", "Select an example or enter a customer ID to see predictions.");
}

function changeCustomer(value) {
    clearResults();
    setError("");
    status("copy-status", "");
    examples.value = customers.some(c => c.customerId === value) ? value : "";
    byId("copy-id").disabled = !customerPattern.test(value);
    chatRequest?.abort();
    conversation.replaceChildren();
    byId("agent-button").disabled = false;
    message.value = "";
    status("agent-error", "");
}

function selectCustomer(id) {
    customerInput.value = id;
    changeCustomer(id);
    loadRecommendations();
}

async function loadExamples() {
    try {
        customers = await request("/api/example-customers");
        examples.replaceChildren(new Option("Custom ID", ""));
        customers.forEach((customer, i) => {
            const count = customer.purchasedCategoryCount;
            const label = `Customer ${String(i + 1).padStart(2, "0")} · ${count} type${count === 1 ? "" : "s"}`;
            examples.add(new Option(label, customer.customerId));
        });
        if (!customers.length) {
            status("examples-status", "No examples have predictions for both product types and products.");
            return;
        }
        examples.disabled = false;
        byId("shuffle-customer").disabled = customers.length < 2;
        // Don't replace a customer typed while the examples were loading.
        if (!customerId() && !customerInput.matches(":focus") && !assistant.open) {
            const example = customers.find(c => c.purchasedCategoryCount >= 3) ?? customers[0];
            selectCustomer(example.customerId);
        }
    } catch {
        examples.replaceChildren(new Option("Examples unavailable", ""));
        status("examples-status", "Could not load example customers. You can still enter an ID.");
    }
}

examples.addEventListener("change", () => {
    if (examples.value) selectCustomer(examples.value);
    else {
        customerInput.value = "";
        changeCustomer("");
        customerInput.focus();
    }
});

byId("shuffle-customer").addEventListener("click", () => {
    const others = customers.filter(c => c.customerId !== customerId());
    if (others.length) selectCustomer(others[Math.floor(Math.random() * others.length)].customerId);
});

customerInput.addEventListener("input", () => changeCustomer(customerId()));
byId("copy-id").addEventListener("click", async () => {
    try {
        await navigator.clipboard.writeText(customerId());
        status("copy-status", "Customer ID copied.");
    } catch {
        customerInput.select();
        status("copy-status", "Copy the selected ID with your keyboard.");
    }
});

byId("search-form").addEventListener("submit", event => {
    event.preventDefault();
    if (!customerPattern.test(customerId())) {
        setError("Enter 64 characters using the digits 0–9 and letters a–f, or choose an example.");
        customerInput.focus();
        return;
    }
    customerInput.value = customerId();
    loadRecommendations(true);
});

async function loadRecommendations(focus = false) {
    const id = customerId();
    if (!customerPattern.test(id)) return;
    clearResults();
    setError("");
    const controller = new AbortController();
    pending = controller;
    status("results-status", "Loading recommendations...");
    byId("results").setAttribute("aria-busy", "true");
    byId("submit-button").disabled = true;
    try {
        const query = new URLSearchParams({ mode, limit: limit.value, requirePrediction: "true" });
        const data = await request(`/api/recommendations/${id}?${query}`, controller.signal);
        if (controller.signal.aborted) return;
        current = data;
        renderHistory(data.purchasedCategories);
        renderRankings();
    } catch (error) {
        if (!controller.signal.aborted) status("results-error", error.message);
    } finally {
        if (!controller.signal.aborted) {
            pending = null;
            status("results-status", "");
            byId("submit-button").disabled = false;
            byId("results").removeAttribute("aria-busy");
            if (focus) byId("results-title").focus();
        }
    }
}

function renderHistory(types) {
    byId("history-section").hidden = false;
    status("history-count", types.length
        ? `${types.length} product type${types.length === 1 ? "" : "s"} bought before`
        : "No purchases in recommendable product types yet.");
    const list = byId("result-purchased");
    const more = byId("more-history");
    list.replaceChildren(...types.map(t => element("li", t)));
    more.hidden = types.length <= 6;
    function toggle(expanded) {
        more.setAttribute("aria-expanded", String(expanded));
        more.textContent = expanded ? "Show fewer" : `Show all ${types.length} types`;
        Array.from(list.children).forEach((item, i) => item.hidden = !expanded && i >= 6);
    }
    toggle(false);
    more.onclick = () => toggle(more.getAttribute("aria-expanded") !== "true");
}

function choices(attribute, update) {
    const buttons = document.querySelectorAll(`[data-${attribute}]`);
    buttons.forEach(button => button.addEventListener("click", () => {
        if (button.getAttribute("aria-pressed") === "true") return;
        for (const other of buttons) other.setAttribute("aria-pressed", String(other === button));
        update(button.dataset[attribute]);
    }));
}

choices("mode", value => {
    mode = value;
    for (const option of limit.options) option.hidden = mode === "personalized" && Number(option.value) > 5;
    if (mode === "personalized" && Number(limit.value) > 5) limit.value = "5";
    loadRecommendations();
});

choices("level", value => {
    level = value;
    limit.hidden = level === "product";
    if (current) renderRankings();
});

limit.addEventListener("change", () => loadRecommendations());

// Local line drawings identify product families, without implying a photo of a specific item.
const garments = [
    [/trouser|jean|legging|tight|jogger|pant(?!ies)/i, "blue", "M6 3h12l2 18h-6l-2-12-2 12H4L6 3Zm0 3h12m-6 0v3M9 6q0 3-3 3m9-3q0 3 3 3"],
    [/sweat|cardigan|hood|jacket|coat|jumper|blazer/i, "sand", "m9 3-4 2-4 11 4 2 2-7v10h10V11l2 7 4-2-4-11-4-2q-3 4-6 0ZM7 18h10M2 14l3.5 2m13 0 3.5-2"],
    [/dress|skirt|jumpsuit/i, "rose", "m9 3-2 4 3 4-5 9q7 2 14 0l-5-9 3-4-2-4-3 3-3-3Zm1 8h4"],
    [/shoe|sneaker|boot|sandal|heel|trainer/i, "mint", "M3 9q4 2 7-3l5 5 5 2q2 1 2 4v2H2v-6Zm0 7h19m-11-8-2 2m5 0-2 2"],
    [/bag|backpack/i, "sand", "M5 8h14l2 13H3L5 8Zm4 2V6a3 3 0 0 1 6 0v4"],
    [/short|boxer/i, "mint", "M5 5h14l2 14h-7l-2-6-2 6H3L5 5Zm0 3h14m-7 0v3"],
    [/bra$|bikini top/i, "rose", "M4 4v6m16-6v6M2 11q5-6 10 3 5-9 10-3 0 7-5 7-4 0-5-4-1 4-5 4-5 0-5-7Z"],
    [/brief|underwear|bikini bottom|thong/i, "rose", "M2 6h20v4q-6 1-8 8h-4q-2-7-8-8Zm0 3h20"],
    [/shirt|top|blouse|t-shirt|vest|polo/i, "blue", "m8 3-6 3 2 6 3-1v10h10V11l3 1 2-6-6-3a4 4 0 0 1-8 0Z"],
    [/sock/i, "mint", "M10 3h8v11l-7 6a4 4 0 0 1-6-5l5-4Zm0 3h8m-4 11q0-4 4-4"],
    [/./, "blue", "M3 3h9l10 10-9 9L3 12ZM9 8a1 1 0 1 1-2 0 1 1 0 1 1 2 0"]
];

function garmentIcon(type) {
    const [, color, path] = garments.find(([pattern]) => pattern.test(type)) ?? garments.at(-1);
    const box = element("span", null, "garment " + color);
    const svg = document.createElementNS("http://www.w3.org/2000/svg", "svg");
    const shape = document.createElementNS(svg.namespaceURI, "path");
    svg.setAttribute("viewBox", "0 0 24 24");
    svg.setAttribute("aria-hidden", "true");
    shape.setAttribute("d", path);
    svg.append(shape);
    box.append(svg);
    return box;
}

function bar(value, max = 1) {
    const meter = element("meter");
    meter.max = max;
    meter.value = Math.max(0, Math.min(max, value));
    meter.setAttribute("aria-hidden", "true");
    return meter;
}

function renderRankings() {
    const types = level === "category";
    const records = types ? current.recommendations : current.products;
    const personalized = current.mode === "personalized";
    byId("type-count").textContent = current.recommendations.length;
    byId("product-count").textContent = current.products.length;
    byId("item-heading").textContent = types ? "Product type" : "Product";
    byId("table-caption").textContent = `${records.length} ${types ? "types" : "products"} for ${shortId(current.customerId)}`;
    status("result-message", current.message || (current.mode !== mode ? "Popularity baseline shown for this customer." : ""));
    byId("score-hint").textContent = personalized
        ? "Scores show relative model rank from 0 to 1. They are not purchase probabilities."
        : "Baseline scores show buyer counts in the last 7 days relative to the most popular item.";
    const rows = byId("result-rows");
    rows.replaceChildren();
    records.forEach((item, i) => {
        const row = element("tr");
        const name = types ? item.category : item.name;
        const identity = element("td");
        const label = element("div", null, "identity");
        const title = element("div", name);
        if (!types) title.append(element("small", item.type));
        label.append(garmentIcon(types ? name : item.type), title);
        identity.append(label);
        const score = element("td");
        const figure = element("div", null, "score");
        figure.append(bar(item.score), element("span", item.score.toFixed(4)));
        score.append(figure);
        const toggle = element("button", null, "icon-button disclose");
        toggle.type = "button";
        toggle.setAttribute("aria-expanded", "false");
        toggle.setAttribute("aria-label", `Details for ${name}`);
        const action = element("td");
        action.append(toggle);
        row.append(element("td", types ? i + 1 : item.rank), identity, score, element("td", item.reason), action);
        const details = element("tr", null, "detail");
        details.id = "detail-" + i;
        details.hidden = true;
        const cell = element("td");
        cell.colSpan = 5;
        if (types) {
            cell.append(element("strong", "Popular products in this type"));
            const list = element("ol");
            for (const product of item.products) {
                const entry = element("li");
                entry.append(element("span", product.name), element("small", product.productCode),
                    element("strong", product.score.toFixed(4)));
                list.append(entry);
            }
            cell.append(list, element("p", item.products.length
                ? "Scores are relative to the most popular product in this type over the last 7 days."
                : "No purchases in this type over the last 7 days."));
        } else {
            cell.append(element("strong", `Product code ${item.productCode}`),
                element("p", "All colour variants are grouped under this code."));
        }
        details.append(cell);
        toggle.setAttribute("aria-controls", details.id);
        row.addEventListener("click", () => {
            details.hidden = !details.hidden;
            toggle.setAttribute("aria-expanded", String(!details.hidden));
        });
        rows.append(row, details);
    });
    byId("empty-level").hidden = records.length > 0;
    byId("rankings").hidden = !records.length;
    byId("results-content").hidden = false;
}

const measures = [
    ["category", "precisionAtK", "Precision", 1],
    ["category", "recallAtK", "Recall", 5],
    ["category", "mapAtK", "MAP", 5],
    ["product", "recallAtK", "Recall", 12],
    ["product", "mapAtK", "MAP", 12]
];

function renderEvaluation(data) {
    const test = data.filter(row => row.split === "test");
    const rows = byId("evaluation-rows");
    const charts = byId("charts");
    rows.replaceChildren();
    charts.replaceChildren();
    const notes = new Set();
    for (const [kind, field, metric, k] of measures) {
        const name = kind === "category" ? "Product types" : "Products";
        const selected = test.find(row => row.level === kind && row.chosen);
        if (!selected) continue;
        const find = model => test.find(row => row.level === kind && row.model === model && row.k === k);
        const model = find(selected.model);
        const baseline = find("baseline");
        if (!model || !baseline) continue;
        const row = element("tr");
        const values = [baseline[field], model[field]];
        row.append(element("th", `${name} · ${metric}@${k}`),
            ...values.map(value => element("td", Number.isFinite(value) ? value.toFixed(4) : "Unavailable")));
        rows.append(row);
        notes.add(`${name} · ${model.model} · ${model.customers.toLocaleString("en")} buyers · ${model.referenceDate}`);
        if (metric === "MAP" && values.every(Number.isFinite)) {
            const chart = element("section", null, "card chart");
            chart.append(element("h2", `${name} · MAP@${k}`));
            const max = Math.max(...values, 0.0001);
            values.forEach((value, i) => {
                const line = element("div", null, "comparison");
                line.append(element("span", i ? "Personalized" : "Baseline"), bar(value, max),
                    element("strong", value.toFixed(4)));
                chart.append(line);
            });
            charts.append(chart);
        }
    }
    status("evaluation-status", rows.children.length ? [...notes].join("\n") : "No test results available.");
    byId("evaluation-wrapper").hidden = !rows.children.length;
}

async function navigate() {
    const performance = location.hash === "#performance";
    byId("forecast-view").hidden = performance;
    byId("performance-view").hidden = !performance;
    byId(performance ? "forecast-link" : "performance-link").removeAttribute("aria-current");
    byId(performance ? "performance-link" : "forecast-link").setAttribute("aria-current", "page");
    if (performance && byId("evaluation-wrapper").hidden) {
        try {
            renderEvaluation(await request("/api/model-evaluation"));
        } catch {
            status("evaluation-status", "Could not load the evaluation. Reopen this page to try again.");
        }
    }
}

document.querySelector(".assistant-open").addEventListener("click", () => {
    const id = current?.customerId;
    const selected = Boolean(id);
    status("agent-context", selected ? `Customer ${shortId(id)}` : "Select a customer for personalized questions.");
    if (!conversation.childElementCount) {
        conversation.append(element("p", selected
            ? "Which picks would you like to explore? I can explain a product, filter the list or compare model results."
            : "I can compare the models on the test week. Choose a customer to ask about individual products.", "answer"));
    }
    const prompts = ["How did the models perform?"];
    if (selected) {
        prompts.unshift("Only show scores above 0.8");
        const first = current?.recommendations[0];
        if (first) prompts.unshift(`Why is ${first.category} recommended?`);
    }
    const suggestions = byId("suggestions");
    suggestions.replaceChildren();
    for (const question of prompts) {
        const button = element("button", question);
        button.type = "button";
        button.addEventListener("click", () => {
            message.value = question;
            message.focus();
        });
        suggestions.append(button);
    }
    assistant.showModal();
    message.focus();
});

byId("close-assistant").addEventListener("click", () => assistant.close());

byId("agent-form").addEventListener("submit", async event => {
    event.preventDefault();
    const question = message.value.trim();
    const id = current?.customerId;
    if (!question) {
        status("agent-error", "Type a question first.");
        message.focus();
        return;
    }
    status("agent-error", "");
    const controller = new AbortController();
    chatRequest = controller;
    const answer = element("div", "Looking up your answer...", "answer");
    conversation.append(element("div", question, "question"), answer);
    conversation.scrollTop = conversation.scrollHeight;
    byId("agent-button").disabled = true;
    message.value = "";
    try {
        const data = await request("/api/agent", controller.signal, { message: question, customerId: id || null });
        answer.textContent = data.reply;
        if (data.toolCalls.length) {
            answer.append(element("small", `Functions used: ${data.toolCalls.map(call => call.name).join(", ")}`));
        }
    } catch (error) {
        answer.textContent = error.message;
        if (!controller.signal.aborted && !message.value) message.value = question;
    } finally {
        if (chatRequest === controller) {
            byId("agent-button").disabled = false;
            conversation.scrollTop = conversation.scrollHeight;
        }
    }
});

window.addEventListener("hashchange", navigate);
navigate();
loadExamples();
