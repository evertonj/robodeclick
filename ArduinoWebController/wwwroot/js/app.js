const state = {
    connected: false,
    busy: false,
    currentX: 0,
    currentY: 0,
    targetX: null,
    targetY: null,
    lastClickPixel: null
};

const els = {
    canvas: document.getElementById("machineCanvas"),
    portSelect: document.getElementById("portSelect"),
    baudRateInput: document.getElementById("baudRateInput"),
    widthInput: document.getElementById("widthInput"),
    heightInput: document.getElementById("heightInput"),
    connectionBadge: document.getElementById("connectionBadge"),
    currentPosition: document.getElementById("currentPosition"),
    lastClick: document.getElementById("lastClick"),
    targetPosition: document.getElementById("targetPosition"),
    commandHistory: document.getElementById("commandHistory"),
    log: document.getElementById("log"),
    buttons: Array.from(document.querySelectorAll("button"))
};

const ctx = els.canvas.getContext("2d");
const connection = new signalR.HubConnectionBuilder()
    .withUrl("/arduinoHub")
    .withAutomaticReconnect()
    .build();

connection.on("portsChanged", fillPorts);
connection.on("stateChanged", applyState);
connection.on("commandSent", command => addHistory(`Enviado: ${command}`, "sent"));
connection.on("responseReceived", response => addHistory(`Recebido: ${response}`, "received"));
connection.on("log", entry => addLog(`${entry.timestamp}  ${entry.message}`));

connection.onreconnected(async () => {
    addLog("SignalR reconectado.");
    await refreshPorts();
});

connection.onclose(() => {
    addLog("ConexÃ£o SignalR encerrada.");
});

bindClick("refreshPortsButton", refreshPorts);
bindClick("connectButton", connectSerial);
bindClick("disconnectButton", () => invoke("Disconnect"));
bindClick("homeButton", () => invoke("Home"));
bindClick("hxButton", () => invoke("HomeX"));
bindClick("hyButton", () => invoke("HomeY"));
bindClick("hzButton", () => invoke("HomeZ"));
bindClick("senButton", () => invoke("Sensors"));
bindClick("zUpButton", () => invoke("ZUp"));
bindClick("zDownButton", () => invoke("ZDown"));
bindClick("zeroButton", () => invoke("ZeroPosition"));
bindClick("jogUpButton", () => jog("UP"));
bindClick("jogDownButton", () => jog("DOWN"));
bindClick("jogLeftButton", () => jog("LEFT"));
bindClick("jogRightButton", () => jog("RIGHT"));
bindClick("clearLogButton", clearLog);
els.widthInput.addEventListener("change", drawCanvas);
els.heightInput.addEventListener("change", drawCanvas);
els.canvas.addEventListener("click", onCanvasClick);

window.addEventListener("resize", drawCanvas);

start();

async function start() {
    drawCanvas();
    try {
        await connection.start();
        addLog("SignalR conectado.");
        await refreshPorts();
    } catch (error) {
        addError(error);
    }
}

async function refreshPorts() {
    try {
        const ports = await connection.invoke("ListPorts");
        fillPorts(ports);
    } catch (error) {
        addError(error);
    }
}

async function connectSerial() {
    const portName = els.portSelect.value;
    const baudRate = Number.parseInt(els.baudRateInput.value, 10) || 115200;
    await invoke("Connect", portName, baudRate);
}

async function jog(direction) {
    addLog(`Jog ${direction}: clique recebido.`);

    if (!state.connected || state.busy) {
        addLog(state.connected ? "Aguarde a fila terminar antes de mover 1 mm." : "Conecte ao Arduino antes de movimentar.");
        return;
    }

    const widthMm = readPositiveNumber(els.widthInput, 200);
    const heightMm = readPositiveNumber(els.heightInput, 200);
    await invoke("Jog", direction, widthMm, heightMm);
}

function bindClick(id, handler) {
    const element = document.getElementById(id);
    if (!element) {
        console.warn(`Elemento nao encontrado: ${id}`);
        return;
    }

    element.addEventListener("click", handler);
}

async function invoke(method, ...args) {
    try {
        setUiBusy(true);
        await connection.invoke(method, ...args);
    } catch (error) {
        addError(error);
    } finally {
        setUiBusy(false);
    }
}

async function onCanvasClick(event) {
    if (!state.connected || state.busy) {
        addLog(state.connected ? "Aguarde a fila terminar antes de clicar novamente." : "Conecte ao Arduino antes de movimentar.");
        return;
    }

    const widthMm = readPositiveNumber(els.widthInput, 200);
    const heightMm = readPositiveNumber(els.heightInput, 200);
    const rect = els.canvas.getBoundingClientRect();
    const scaleX = els.canvas.width / rect.width;
    const scaleY = els.canvas.height / rect.height;
    const pixelX = (event.clientX - rect.left) * scaleX;
    const pixelY = (event.clientY - rect.top) * scaleY;
    const targetX = round2(((els.canvas.width - pixelX) / els.canvas.width) * widthMm);
    const targetY = round2((pixelY / els.canvas.height) * heightMm);

    state.lastClickPixel = { x: Math.round(pixelX), y: Math.round(pixelY) };
    state.targetX = targetX;
    state.targetY = targetY;
    updateReadouts();
    drawCanvas();

    await invoke("MoveTo", targetX, targetY);
}

function fillPorts(ports) {
    const selected = els.portSelect.value;
    els.portSelect.innerHTML = "";

    if (!ports || ports.length === 0) {
        const option = document.createElement("option");
        option.value = "";
        option.textContent = "Nenhuma porta encontrada";
        els.portSelect.appendChild(option);
        return;
    }

    for (const port of ports) {
        const option = document.createElement("option");
        option.value = port;
        option.textContent = port;
        els.portSelect.appendChild(option);
    }

    if (ports.includes(selected)) {
        els.portSelect.value = selected;
    }
}

function applyState(snapshot) {
    state.connected = snapshot.isConnected;
    state.busy = snapshot.isBusy;
    state.currentX = Number(snapshot.currentX);
    state.currentY = Number(snapshot.currentY);
    state.targetX = snapshot.targetX === null ? state.targetX : Number(snapshot.targetX);
    state.targetY = snapshot.targetY === null ? state.targetY : Number(snapshot.targetY);

    els.connectionBadge.textContent = snapshot.lastStatus || (state.connected ? "Conectado" : "Desconectado");
    els.connectionBadge.classList.toggle("connected", state.connected);
    els.connectionBadge.classList.toggle("disconnected", !state.connected);

    updateReadouts();
    drawCanvas();
    setUiBusy(false);
}

function updateReadouts() {
    els.currentPosition.textContent = `${formatMm(state.currentX)} / ${formatMm(state.currentY)} mm`;
    els.lastClick.textContent = state.lastClickPixel
        ? `${state.lastClickPixel.x}px / ${state.lastClickPixel.y}px`
        : "-";
    els.targetPosition.textContent = state.targetX === null || state.targetY === null
        ? "-"
        : `${formatMm(state.targetX)} / ${formatMm(state.targetY)} mm`;
}

function drawCanvas() {
    const width = els.canvas.width;
    const height = els.canvas.height;
    const widthMm = readPositiveNumber(els.widthInput, 200);
    const heightMm = readPositiveNumber(els.heightInput, 200);

    ctx.clearRect(0, 0, width, height);
    ctx.fillStyle = "#fbfcfd";
    ctx.fillRect(0, 0, width, height);

    drawGrid(width, height);
    drawAxes(width, height);

    if (state.targetX !== null && state.targetY !== null) {
        drawPoint(mmToPixelX(state.targetX, widthMm, width), mmToPixelY(state.targetY, heightMm, height), "#c2410c", "Alvo");
    }

    drawPoint(mmToPixelX(state.currentX, widthMm, width), mmToPixelY(state.currentY, heightMm, height), "#1677c8", "Atual");
}

function drawGrid(width, height) {
    ctx.strokeStyle = "#e4eaee";
    ctx.lineWidth = 1;

    for (let i = 0; i <= 10; i++) {
        const pos = (i / 10) * width;
        ctx.beginPath();
        ctx.moveTo(pos, 0);
        ctx.lineTo(pos, height);
        ctx.stroke();

        ctx.beginPath();
        ctx.moveTo(0, pos);
        ctx.lineTo(width, pos);
        ctx.stroke();
    }
}

function drawAxes(width, height) {
    ctx.strokeStyle = "#29343a";
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.moveTo(width, 0);
    ctx.lineTo(0, 0);
    ctx.moveTo(width, 0);
    ctx.lineTo(width, height);
    ctx.stroke();

    ctx.fillStyle = "#29343a";
    ctx.font = "16px Arial";
    ctx.fillText("X", 12, 22);
    ctx.fillText("Y", width - 22, height - 12);
    ctx.fillText("0,0", width - 46, 22);
}

function drawPoint(x, y, color, label) {
    ctx.fillStyle = color;
    ctx.beginPath();
    ctx.arc(x, y, 8, 0, Math.PI * 2);
    ctx.fill();

    ctx.font = "14px Arial";
    ctx.fillText(label, Math.min(x + 12, els.canvas.width - 54), Math.max(y - 12, 18));
}

function mmToPixelX(x, widthMm, canvasWidth) {
    return clamp(canvasWidth - (x / widthMm) * canvasWidth, 0, canvasWidth);
}

function mmToPixelY(y, heightMm, canvasHeight) {
    return clamp((y / heightMm) * canvasHeight, 0, canvasHeight);
}

function setUiBusy(localBusy) {
    const busy = localBusy || state.busy;
    for (const button of els.buttons) {
        if (button.id === "clearLogButton" || button.id === "refreshPortsButton") {
            continue;
        }
        button.disabled = busy && button.id !== "disconnectButton";
    }
    els.canvas.style.opacity = state.busy ? "0.72" : "1";
}

function addHistory(message, kind) {
    appendLine(els.commandHistory, message, kind);
}

function addLog(message) {
    appendLine(els.log, message, "");
}

function addError(error) {
    const message = error?.message || String(error);
    appendLine(els.log, message, "error");
}

function appendLine(container, message, kind) {
    const line = document.createElement("div");
    line.className = `entry ${kind}`.trim();
    line.textContent = message;
    container.appendChild(line);
    container.scrollTop = container.scrollHeight;
}

function clearLog() {
    els.commandHistory.innerHTML = "";
    els.log.innerHTML = "";
}

function readPositiveNumber(input, fallback) {
    const value = Number.parseFloat(input.value);
    return Number.isFinite(value) && value > 0 ? value : fallback;
}

function round2(value) {
    return Math.round((value + Number.EPSILON) * 100) / 100;
}

function formatMm(value) {
    return Number(value).toLocaleString("pt-BR", {
        minimumFractionDigits: 0,
        maximumFractionDigits: 2
    });
}

function clamp(value, min, max) {
    return Math.min(max, Math.max(min, value));
}


