"use strict";

// All API data is written with textContent, never innerHTML, so it can never run as HTML.
const CUSTOMER_ID_PATTERN = /^[0-9a-f]{64}$/;

const form = document.getElementById("search-form");
const customerInput = document.getElementById("customer-id");
const customerError = document.getElementById("customer-id-error");
const limitSelect = document.getElementById("limit");
const modeSelect = document.getElementById("mode");
const resultMode = document.getElementById("result-mode");
const scoreHintPersonalized = document.getElementById("score-hint-personalized");
const scoreHintBaseline = document.getElementById("score-hint-baseline");

const evaluationStatus = document.getElementById("evaluation-status");
const evaluationWrapper = document.getElementById("evaluation-wrapper");
const evaluationRows = document.getElementById("evaluation-rows");

const MODE_LABELS = {
    personalized: "Personalized model",
    baseline: "Baseline (popularity)",
};
const submitButton = document.getElementById("submit-button");

const examplesStatus = document.getElementById("examples-status");
const examplesList = document.getElementById("examples-list");

const results = document.getElementById("results");
const resultsTitle = document.getElementById("results-title");
const resultsStatus = document.getElementById("results-status");
const resultsError = document.getElementById("results-error");
const resultsContent = document.getElementById("results-content");
const resultCustomer = document.getElementById("result-customer");
const resultPurchased = document.getElementById("result-purchased");
const resultMessage = document.getElementById("result-message");
const resultRows = document.getElementById("result-rows");
const productRows = document.getElementById("product-rows");

function show(element, visible) {
    element.hidden = !visible;
}

function setFieldError(message) {
    customerError.textContent = message;
    show(customerError, Boolean(message));
    customerInput.setAttribute("aria-invalid", message ? "true" : "false");
}

function shortId(customerId) {
    return `${customerId.slice(0, 12)}...${customerId.slice(-6)}`;
}

// Customers who only bought Unknown articles also have 0 recommendable product types,
// so the label must not claim they never bought anything.
function categoryCountLabel(count) {
    if (count === 0) {
        return "No recommendable purchases yet";
    }
    return count === 1 ? "1 product type bought" : `${count} product types bought`;
}

async function readProblem(response) {
    try {
        const problem = await response.json();
        return { title: problem.title ?? "Request failed", detail: problem.detail ?? "" };
    } catch {
        return { title: "Request failed", detail: `The server answered with status ${response.status}.` };
    }
}

function showError(title, detail) {
    resultsError.replaceChildren();
    const heading = document.createElement("strong");
    heading.textContent = title;
    const text = document.createElement("span");
    text.textContent = detail;
    resultsError.append(heading, text);
    show(resultsError, true);
    show(resultsContent, false);
}

// The most bought products inside a recommended product type, in a collapsible list.
function renderProducts(products) {
    if (products.length === 0) {
        const empty = document.createElement("p");
        empty.className = "products-empty";
        empty.textContent = "No purchases of this product type in the last 7 days.";
        return empty;
    }

    const details = document.createElement("details");
    details.className = "products";
    const summary = document.createElement("summary");
    summary.textContent = products.length === 1 ? "1 top product" : `${products.length} top products`;

    const list = document.createElement("ol");
    for (const product of products) {
        const item = document.createElement("li");
        const name = document.createElement("span");
        name.textContent = product.name;
        const meta = document.createElement("span");
        meta.className = "product-meta";
        meta.textContent = `${product.type}, product ${product.productCode}, score ${product.score.toFixed(2)}`;
        item.append(name, meta);
        list.append(item);
    }

    details.append(summary, list);
    return details;
}

function scoreCell(score) {
    const cell = document.createElement("td");
    const wrapper = document.createElement("div");
    wrapper.className = "score";
    const value = document.createElement("span");
    value.textContent = score.toFixed(4);
    const bar = document.createElement("div");
    bar.className = "score-bar";
    bar.setAttribute("aria-hidden", "true");
    const fill = document.createElement("div");
    fill.className = "score-fill";
    fill.style.width = `${Math.max(0, Math.min(1, score)) * 100}%`;
    bar.append(fill);
    wrapper.append(value, bar);
    cell.append(wrapper);
    return cell;
}

function renderRecommendations(data) {
    resultCustomer.textContent = data.customerId;
    resultMode.textContent = MODE_LABELS[data.mode] ?? data.mode;
    show(scoreHintPersonalized, data.mode === "personalized");
    show(scoreHintBaseline, data.mode !== "personalized");

    resultPurchased.replaceChildren();
    if (data.purchasedCategories.length === 0) {
        const item = document.createElement("li");
        item.textContent = "No recommendable product type yet";
        resultPurchased.append(item);
    } else {
        for (const category of data.purchasedCategories) {
            const item = document.createElement("li");
            item.textContent = category;
            resultPurchased.append(item);
        }
    }

    resultMessage.textContent = data.message ?? "";
    show(resultMessage, Boolean(data.message));

    resultRows.replaceChildren();
    data.recommendations.forEach((recommendation, index) => {
        const row = document.createElement("tr");

        const rank = document.createElement("td");
        rank.textContent = String(index + 1);

        const category = document.createElement("td");
        const categoryName = document.createElement("span");
        categoryName.textContent = recommendation.category;
        category.append(categoryName, renderProducts(recommendation.products));

        const reason = document.createElement("td");
        reason.textContent = recommendation.reason;

        row.append(rank, category, scoreCell(recommendation.score), reason);
        resultRows.append(row);
    });

    productRows.replaceChildren();
    for (const product of data.products) {
        const row = document.createElement("tr");
        const rank = document.createElement("td");
        rank.textContent = String(product.rank);
        const name = document.createElement("td");
        const productName = document.createElement("span");
        productName.textContent = product.name;
        const meta = document.createElement("span");
        meta.className = "product-meta";
        meta.textContent = `${product.type}, product ${product.productCode}`;
        name.append(productName, meta);
        const reason = document.createElement("td");
        reason.textContent = product.reason;
        row.append(rank, name, scoreCell(product.score), reason);
        productRows.append(row);
    }

    show(document.getElementById("result-table"), data.recommendations.length > 0);
    show(document.getElementById("product-table"), data.products.length > 0);
    show(resultsError, false);
    show(resultsContent, true);
}

async function loadRecommendations(customerId) {
    show(results, true);
    show(resultsError, false);
    show(resultsContent, false);
    resultsStatus.textContent = "Loading recommendations...";
    show(resultsStatus, true);
    submitButton.disabled = true;
    results.setAttribute("aria-busy", "true");

    try {
        const url = `/api/recommendations/${encodeURIComponent(customerId)}`
            + `?limit=${encodeURIComponent(limitSelect.value)}&mode=${encodeURIComponent(modeSelect.value)}`;
        const response = await fetch(url, { headers: { Accept: "application/json" } });
        if (!response.ok) {
            const problem = await readProblem(response);
            showError(problem.title, problem.detail);
            return;
        }
        renderRecommendations(await response.json());
    } catch {
        showError("Connection problem", "The API could not be reached. Check that it is running and try again.");
    } finally {
        show(resultsStatus, false);
        submitButton.disabled = false;
        results.removeAttribute("aria-busy");
        // Show the whole result and move keyboard and screen reader focus to it.
        results.scrollIntoView({ block: "start" });
        resultsTitle.focus({ preventScroll: true });
    }
}

form.addEventListener("submit", (event) => {
    event.preventDefault();
    const customerId = customerInput.value.trim().toLowerCase();

    if (!customerId) {
        setFieldError("Enter a customer ID or select an example customer.");
        customerInput.focus();
        return;
    }
    if (!CUSTOMER_ID_PATTERN.test(customerId)) {
        setFieldError("A customer ID has exactly 64 characters: digits 0-9 and letters a-f.");
        customerInput.focus();
        return;
    }

    setFieldError("");
    customerInput.value = customerId;
    loadRecommendations(customerId);
});

async function loadExampleCustomers() {
    try {
        const response = await fetch("/api/example-customers", { headers: { Accept: "application/json" } });
        if (!response.ok) {
            const problem = await readProblem(response);
            examplesStatus.textContent = `${problem.title}. ${problem.detail}`;
            return;
        }

        const customers = await response.json();
        examplesList.replaceChildren();
        for (const customer of customers) {
            const item = document.createElement("li");
            const button = document.createElement("button");
            button.type = "button";
            button.className = "example-button";

            const id = document.createElement("span");
            id.className = "mono";
            id.textContent = shortId(customer.customerId);
            const count = document.createElement("span");
            count.className = "count";
            count.textContent = categoryCountLabel(customer.purchasedCategoryCount);
            button.append(id, count);
            button.setAttribute("aria-label", `Load recommendations for example customer with ${categoryCountLabel(customer.purchasedCategoryCount)}`);

            button.addEventListener("click", () => {
                customerInput.value = customer.customerId;
                setFieldError("");
                loadRecommendations(customer.customerId);
            });

            item.append(button);
            examplesList.append(item);
        }

        show(examplesStatus, customers.length === 0);
        examplesStatus.textContent = customers.length === 0 ? "No example customers available." : "";
        show(examplesList, customers.length > 0);
    } catch {
        examplesStatus.textContent = "Example customers could not be loaded. Check that the API is running.";
    }
}

function formatMetric(value) {
    return typeof value === "number" ? value.toFixed(4) : "Not available";
}

// Shows the test results: the popularity baseline next to the model chosen on the validation week, per level.
const EVALUATION_LINES = [
    { level: "category", label: "Product types", metric: "precisionAtK", name: "precision", k: 1 },
    { level: "category", label: "Product types", metric: "recallAtK", name: "recall", k: 5 },
    { level: "category", label: "Product types", metric: "mapAtK", name: "MAP", k: 5 },
    { level: "product", label: "Products", metric: "recallAtK", name: "recall", k: 12 },
    { level: "product", label: "Products", metric: "mapAtK", name: "MAP", k: 12 },
];

function renderEvaluation(rows) {
    const test = rows.filter((row) => row.split === "test");
    const chosen = {
        category: test.find((row) => row.level === "category" && row.chosen),
        product: test.find((row) => row.level === "product" && row.chosen),
    };
    const lines = [];
    for (const line of EVALUATION_LINES) {
        const model = chosen[line.level];
        if (!model) {
            continue;
        }
        const find = (name) => test.find((row) => row.level === line.level && row.model === name && row.k === line.k);
        const baseline = find("baseline");
        const personalized = find(model.model);
        if (baseline && personalized) {
            lines.push([`${line.label}, ${line.name}@${line.k}`, baseline[line.metric], personalized[line.metric]]);
        }
    }

    evaluationRows.replaceChildren();
    for (const [label, baselineValue, modelValue] of lines) {
        const row = document.createElement("tr");
        for (const text of [label, formatMetric(baselineValue), formatMetric(modelValue)]) {
            const cell = document.createElement("td");
            cell.textContent = text;
            row.append(cell);
        }
        evaluationRows.append(row);
    }

    if (lines.length === 0) {
        evaluationStatus.textContent = "No evaluation results are available.";
        return;
    }
    const first = chosen.category ?? chosen.product;
    evaluationStatus.textContent = `Test week from ${first.referenceDate}, ${first.customers.toLocaleString("en")} customers.`
        + (chosen.category ? ` Model for product types: ${chosen.category.model}.` : "")
        + (chosen.product ? ` Model for products: ${chosen.product.model}.` : "");
    show(evaluationWrapper, true);
}

async function loadEvaluation() {
    try {
        const response = await fetch("/api/model-evaluation", { headers: { Accept: "application/json" } });
        if (!response.ok) {
            const problem = await readProblem(response);
            evaluationStatus.textContent = `${problem.title}. ${problem.detail}`;
            return;
        }
        renderEvaluation(await response.json());
    } catch {
        evaluationStatus.textContent = "The evaluation could not be loaded. Check that the API is running.";
    }
}

const agentForm = document.getElementById("agent-form");
const agentMessage = document.getElementById("agent-message");
const agentError = document.getElementById("agent-error");
const agentButton = document.getElementById("agent-button");
const agentStatus = document.getElementById("agent-status");
const agentResult = document.getElementById("agent-result");
const agentReply = document.getElementById("agent-reply");
const agentTools = document.getElementById("agent-tools");

function setAgentError(message) {
    agentError.textContent = message;
    show(agentError, Boolean(message));
    agentMessage.setAttribute("aria-invalid", message ? "true" : "false");
}

agentForm.addEventListener("submit", async (event) => {
    event.preventDefault();
    const message = agentMessage.value.trim();
    const customerId = customerInput.value.trim().toLowerCase();
    if (!message) {
        setAgentError("Type a question first.");
        agentMessage.focus();
        return;
    }
    if (customerId && !CUSTOMER_ID_PATTERN.test(customerId)) {
        setAgentError("The customer ID in the field above is not a valid 64-character hash.");
        return;
    }

    setAgentError("");
    show(agentResult, false);
    agentStatus.textContent = "The assistant is thinking...";
    show(agentStatus, true);
    agentButton.disabled = true;
    try {
        const response = await fetch("/api/agent", {
            method: "POST",
            headers: { "Content-Type": "application/json", Accept: "application/json" },
            body: JSON.stringify({ message, customerId: customerId || null }),
        });
        if (!response.ok) {
            const problem = await readProblem(response);
            agentStatus.textContent = response.status === 429
                ? "Too many questions in a short time. Wait a minute and try again."
                : `${problem.title}. ${problem.detail}`;
            return;
        }
        const data = await response.json();
        agentReply.textContent = data.reply;
        agentTools.textContent = data.toolCalls.length > 0
            ? data.toolCalls.map((call) => call.name).join(", ")
            : "none";
        show(agentStatus, false);
        show(agentResult, true);
    } catch {
        agentStatus.textContent = "The assistant could not be reached. Check that the API is running.";
    } finally {
        agentButton.disabled = false;
    }
});

loadExampleCustomers();
loadEvaluation();
