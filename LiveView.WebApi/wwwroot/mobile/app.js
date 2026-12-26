import { MjpegParser } from './mjpeg.js';
import { language, text } from './texts.js';

const tokenKey = 'liveview.token';
const reconnectDelay = 3000;

/** The picture is shown as stalled when no image arrives for this long. */
const stallTimeout = 5000;

const element = id => document.getElementById(id);
const pages = ['login', 'list', 'camera'];

/** Null when nobody is logged in. */
let token = localStorage.getItem(tokenKey);

class HttpError extends Error {
    constructor(status) {
        super(`HTTP ${status}`);
        this.status = status;
    }
}

const describe = error => text(error instanceof HttpError ? 'serverError' : 'noServer');

async function callApi(path, options = {}) {
    const response = await fetch(`/api/${path}`, { ...options, headers: { ...options.headers, Authorization: `Bearer ${token}` } });
    if (response.status === 401) {
        logOut();
    }

    if (!response.ok) {
        throw new HttpError(response.status);
    }

    return response;
}

function show(page) {
    for (const id of pages) {
        element(id).hidden = id !== page;
    }
}

// Login

element('login').addEventListener('submit', async event => {
    event.preventDefault();
    const button = event.target.querySelector('button');
    element('loginError').textContent = '';
    button.disabled = true;
    try {
        const response = await fetch('/api/auth/login', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ username: element('username').value, password: element('password').value })
        });
        if (response.ok) {
            token = (await response.json()).token;
            localStorage.setItem(tokenKey, token);
            element('password').value = '';
            await openList();
        } else {
            element('loginError').textContent = text({ 401: 'wrongLogin', 429: 'tooManyLogins' }[response.status] ?? 'serverError');
        }
    } catch {
        element('loginError').textContent = text('noServer');
    } finally {
        button.disabled = false;
    }
});

function logOut() {
    // First: the stop of a moving camera needs the token.
    closeCamera();
    token = null;
    localStorage.removeItem(tokenKey);
    show('login');
}

element('logout').addEventListener('click', logOut);

// Camera list

async function openList() {
    show('list');
    const list = element('cameras');
    const message = element('listMessage');
    message.textContent = text('loading');
    try {
        const cameras = await (await callApi('live/cameras')).json();
        list.replaceChildren(...cameras.map(createListItem));
        message.textContent = cameras.length ? '' : text('noCameras');
    } catch (error) {
        message.textContent = describe(error);
    }
}

function createListItem(camera) {
    const button = document.createElement('button');
    button.type = 'button';
    button.disabled = !camera.canView;
    button.append(camera.name ?? `#${camera.id}`);
    const details = document.createElement('small');
    details.textContent = camera.canView ? camera.server ?? '' : text('cannotView');
    button.append(details);
    button.addEventListener('click', () => {
        // The back button of the phone returns to the list.
        history.pushState({ camera: camera.id }, '');
        openCamera(camera);
    });
    const item = document.createElement('li');
    item.append(button);
    return item;
}

element('reload').addEventListener('click', openList);

// Live picture

/** The opened camera, null on the other pages. */
let opened = null;

/** Sends a PTZ command to the opened camera. */
let send = null;
let streaming = null;
let wakeLock = null;

function openCamera(camera) {
    opened = camera;
    send = createCommandSender(camera.id);
    element('cameraName').textContent = camera.name ?? `#${camera.id}`;
    const canvas = element('canvas');
    canvas.getContext('2d').clearRect(0, 0, canvas.width, canvas.height);
    createControls(camera);
    show('camera');
    startStream();
}

function closeCamera() {
    releaseMove();
    stopStream();
    opened = null;
    if (document.fullscreenElement) {
        document.exitFullscreen();
    }
}

function startStream() {
    stopStream();
    streaming = new AbortController();
    receive(opened.id, streaming.signal);
    // The screen stays on while a camera is watched; not every browser can do it.
    navigator.wakeLock?.request('screen').then(lock => {
        if (streaming) {
            wakeLock = lock;
        } else {
            lock.release();
        }
    }, () => { });
}

function stopStream() {
    streaming?.abort();
    streaming = null;
    wakeLock?.release();
    wakeLock = null;
}

/** Shows the stream until it is aborted, opens it again after every error. */
async function receive(cameraId, signal) {
    let stallTimer;
    const setMessage = key => {
        element('pictureMessage').textContent = key ? text(key) : '';
        element('picture').classList.toggle('stalled', Boolean(key));
    };
    const imageShown = () => {
        setMessage(null);
        clearTimeout(stallTimer);
        stallTimer = setTimeout(() => setMessage('noPicture'), stallTimeout);
    };
    signal.addEventListener('abort', () => clearTimeout(stallTimer));

    setMessage('connecting');
    while (!signal.aborted) {
        try {
            const response = await callApi(`live/cameras/${cameraId}/stream`, { signal });
            const reader = response.body.getReader();
            const parser = new MjpegParser();
            const draw = createPainter(signal, imageShown);
            for (;;) {
                const { done, value } = await reader.read();
                if (done) {
                    break;
                }

                // Only the newest image is drawn when several arrived at once.
                const image = parser.push(value).at(-1);
                if (image) {
                    draw(image);
                }
            }
        } catch (error) {
            if (!signal.aborted) {
                console.warn(error);
            }
        }

        if (!signal.aborted) {
            clearTimeout(stallTimer);
            setMessage('noPicture');
            await new Promise(resolve => setTimeout(resolve, reconnectDelay));
        }
    }
}

/** Draws the images one after the other; an image that arrives while the previous one is being decoded replaces the waiting one. */
function createPainter(signal, imageShown) {
    const canvas = element('canvas');
    const context = canvas.getContext('2d');
    let waiting = null;
    let busy = false;

    return async image => {
        waiting = image;
        if (busy) {
            return;
        }

        busy = true;
        while (waiting && !signal.aborted) {
            const jpeg = waiting;
            waiting = null;
            try {
                const bitmap = await createImageBitmap(new Blob([jpeg], { type: 'image/jpeg' }));
                if (!signal.aborted) {
                    if (canvas.width !== bitmap.width || canvas.height !== bitmap.height) {
                        canvas.width = bitmap.width;
                        canvas.height = bitmap.height;
                    }

                    context.drawImage(bitmap, 0, 0);
                    imageShown();
                }

                bitmap.close();
            } catch (error) {
                // A damaged image: the next one is drawn.
                console.warn(error);
            }
        }

        busy = false;
    };
}

element('back').addEventListener('click', () => history.back());

window.addEventListener('popstate', () => {
    if (opened) {
        closeCamera();
        openList();
    }
});

// A page in the background uses no mobile data, and it must not leave a camera moving.
document.addEventListener('visibilitychange', () => {
    if (!opened) {
        return;
    }

    if (document.hidden) {
        releaseMove();
        stopStream();
    } else {
        startStream();
    }
});

element('fullscreen').hidden = !document.fullscreenEnabled;
element('fullscreen').addEventListener('click', () => {
    if (document.fullscreenElement) {
        document.exitFullscreen();
    } else {
        element('camera').requestFullscreen();
    }
});

// PTZ

const padButtons = [
    ['PTZ_Up_And_Left', '↖'], ['PTZ_Up', '↑'], ['PTZ_Up_And_Right', '↗'],
    ['PTZ_Left', '←'], ['PTZ_Stop', '■'], ['PTZ_Right', '→'],
    ['PTZ_Down_And_Left', '↙'], ['PTZ_Down', '↓'], ['PTZ_Down_And_Right', '↘']
];
const zoomButtons = [['PTZ_Zoom_In', '+'], ['PTZ_Zoom_Out', '−']];

/** The button of the move that runs now. */
let moving = null;

function createControls(camera) {
    const has = name => camera.functions.includes(name);
    const createButtons = (definitions, keepPlace) => definitions.some(([name]) => has(name))
        ? definitions.filter(([name]) => keepPlace || has(name)).map(([name, sign]) => has(name) ? createMoveButton(name, sign) : document.createElement('span'))
        : [];

    element('pad').replaceChildren(...createButtons(padButtons, true));
    element('zoom').replaceChildren(...createButtons(zoomButtons, false));
    element('presets').replaceChildren(...camera.functions
        .filter(name => name === 'PTZ_Go_To_Home' || name.startsWith('PTZ_Load_Preset_'))
        .map(name => {
            const button = document.createElement('button');
            button.type = 'button';
            button.textContent = name === 'PTZ_Go_To_Home' ? text('home') : `${text('preset')} ${name.split('_').at(-1)}`;
            button.addEventListener('click', () => send(name));
            return button;
        }));
    element('controlError').textContent = '';
}

/** The camera moves while the button is held down. */
function createMoveButton(name, sign) {
    const button = document.createElement('button');
    button.type = 'button';
    button.textContent = sign;
    button.setAttribute('aria-label', text(name));
    button.addEventListener('contextmenu', event => event.preventDefault());
    if (name === 'PTZ_Stop') {
        button.addEventListener('click', () => send(name));
        return button;
    }

    const press = () => {
        if (!opened) {
            // A finger that stayed on the button after the camera was closed.
            return;
        }

        releaseMove();
        moving = button;
        button.classList.add('active');
        send(name);
    };
    button.addEventListener('pointerdown', event => {
        button.setPointerCapture(event.pointerId);
        press();
    });
    for (const type of ['pointerup', 'pointercancel', 'lostpointercapture', 'keyup', 'blur']) {
        button.addEventListener(type, () => {
            if (moving === button) {
                releaseMove();
            }
        });
    }

    button.addEventListener('keydown', event => {
        if ((event.key === 'Enter' || event.key === ' ') && !event.repeat) {
            press();
        }
    });
    return button;
}

function releaseMove() {
    if (!moving) {
        return;
    }

    moving.classList.remove('active');
    moving = null;
    if (opened.functions.includes('PTZ_Stop')) {
        send('PTZ_Stop');
    }
}

/**
 * Sends the commands of a camera one after the other, so a stop never overtakes its move. A command that comes while one is being sent
 * replaces the waiting one: a slow camera does not lag behind the finger. Every camera has its own sender, so the stop of the previous
 * camera is not replaced by a command of the next one.
 */
function createCommandSender(cameraId) {
    let waiting = null;
    let sending = false;

    return async name => {
        waiting = name;
        if (sending) {
            return;
        }

        sending = true;
        while (waiting) {
            const command = waiting;
            waiting = null;
            let error = '';
            try {
                // keepalive: the stop is sent even when the page is being closed.
                await callApi(`live/cameras/${cameraId}/functions/${command}`, { method: 'POST', keepalive: true });
            } catch (exception) {
                error = exception instanceof HttpError ? text('commandFailed') : text('noServer');
            }

            element('controlError').textContent = error;
        }

        sending = false;
    };
}

// Start

document.documentElement.lang = language;
for (const item of document.querySelectorAll('[data-text]')) {
    item.textContent = text(item.dataset.text);
}

for (const item of document.querySelectorAll('[data-label]')) {
    item.setAttribute('aria-label', text(item.dataset.label));
}

if (token) {
    openList();
} else {
    show('login');
}
