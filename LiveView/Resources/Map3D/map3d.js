// The 3D model of a map (see Map3DView.cs): it can be rotated, moved and zoomed, and the objects of the map are shown over it.
// The page gets everything from LiveView (no network): the model as model.glb, the pictures of the cameras as picture/<id>, the rest in messages.
import * as THREE from 'three';
import { OrbitControls } from './three/jsm/controls/OrbitControls.js';
import { RoomEnvironment } from './three/jsm/environments/RoomEnvironment.js';
import { GLTFLoader } from './three/jsm/loaders/GLTFLoader.js';
import { DRACOLoader } from './three/jsm/loaders/DRACOLoader.js';
import { MeshoptDecoder } from './three/jsm/libs/meshopt_decoder.module.js';

const PICTURE_REFRESH_INTERVAL = 200;
const MIN_MARKER_SIZE = 16;
// An object can be this many times as far from the middle of the model as the edge of the model.
const MAX_OBJECT_DISTANCE = 4;

const element = id => document.getElementById(id);
const canvas = element('canvas');
const zoom = element('zoom');
const host = window.chrome?.webview;
const send = message => host?.postMessage(message);

const markers = new Map();
let texts = {};
let editable = false;
let model = null;
let modelBounds = null;
let modelRadius = 1;
let loadCount = 0;
let renderPending = false;

const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(45, 1, 0.1, 1000);
let renderer;
let controls;

function initialize() {
    renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.toneMapping = THREE.NeutralToneMapping;

    const environment = new THREE.PMREMGenerator(renderer);
    scene.environment = environment.fromScene(new RoomEnvironment(), 0.04).texture;
    environment.dispose();
    // Dim enough that the shape of a white model is seen too.
    scene.environmentIntensity = 0.45;
    const sun = new THREE.DirectionalLight(0xffffff, 1.6);
    sun.position.set(1, 2, 0.6);
    scene.add(sun);

    controls = new OrbitControls(camera, canvas);
    controls.zoomToCursor = true;
    controls.addEventListener('change', () => {
        showZoom();
        requestRender();
    });

    new ResizeObserver(resize).observe(document.body);
    resize();
}

function resize() {
    const width = document.body.clientWidth;
    const height = document.body.clientHeight;
    if (width > 0 && height > 0) {
        renderer.setSize(width, height, false);
        camera.aspect = width / height;
        camera.updateProjectionMatrix();
        requestRender();
    }
}

// Only when something has changed: the map is on the screen all day.
function requestRender() {
    if (!renderPending) {
        renderPending = true;
        requestAnimationFrame(() => {
            renderPending = false;
            renderer.render(scene, camera);
            placeMarkers();
        });
    }
}

// ---- Model ----

async function loadModel(version) {
    const count = ++loadCount;
    removeModel();
    showMessage(texts.loading);
    const draco = new DRACOLoader().setDecoderPath('./three/jsm/libs/draco/gltf/');
    try {
        const response = await fetch(`model.glb?version=${version}`);
        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }

        const loader = new GLTFLoader().setDRACOLoader(draco).setMeshoptDecoder(MeshoptDecoder);
        const gltf = await loader.parseAsync(await response.arrayBuffer(), '');
        if (count !== loadCount) {
            dispose(gltf.scene);
            return;
        }

        model = gltf.scene;
        scene.add(model);
        model.updateWorldMatrix(true, true);
        modelBounds = new THREE.Box3().setFromObject(model);
        frameModel();
        showMessage('');
        element('tools').hidden = false;
        send({ type: 'loaded' });
    } catch (error) {
        if (count === loadCount) {
            showMessage(texts.failed);
            send({ type: 'failed', message: String(error?.message ?? error) });
        }
    } finally {
        draco.dispose();
    }
}

function removeModel() {
    element('tools').hidden = true;
    if (model) {
        scene.remove(model);
        dispose(model);
        model = null;
        requestRender();
    }
}

function dispose(object) {
    object.traverse(node => {
        node.geometry?.dispose();
        for (const material of [node.material ?? []].flat()) {
            for (const value of Object.values(material)) {
                if (value?.isTexture) {
                    value.dispose();
                    value.source?.data?.close?.();
                }
            }
            material.dispose();
        }
    });
}

/** Shows the whole model and the objects next to it, from above at an angle. */
function frameModel() {
    modelRadius = modelBounds.getBoundingSphere(new THREE.Sphere()).radius || 1;
    const bounds = modelBounds.clone();
    markers.forEach(marker => bounds.expandByPoint(marker.position));
    const sphere = bounds.getBoundingSphere(new THREE.Sphere());
    const radius = sphere.radius || 1;
    const verticalAngle = THREE.MathUtils.degToRad(camera.fov / 2);
    const horizontalAngle = Math.atan(Math.tan(verticalAngle) * camera.aspect);
    const distance = radius / Math.sin(Math.min(verticalAngle, horizontalAngle));

    controls.minDistance = modelRadius * 0.02;
    controls.maxDistance = distance * 4;
    camera.near = modelRadius * 0.004;
    camera.far = controls.maxDistance + radius * 4 + modelRadius * MAX_OBJECT_DISTANCE;
    camera.updateProjectionMatrix();
    controls.target.copy(sphere.center);
    camera.position.set(0.6, 0.55, 1).setLength(distance).add(sphere.center);
    controls.update();
    showZoom();
    requestRender();
}

// ---- Zoom: every step of the slider changes the distance by the same factor ----

function showZoom() {
    zoom.value = 100 * Math.log(controls.maxDistance / controls.getDistance()) / Math.log(controls.maxDistance / controls.minDistance);
}

function zoomTo(percent) {
    const distance = controls.maxDistance * Math.pow(controls.minDistance / controls.maxDistance, THREE.MathUtils.clamp(percent, 0, 100) / 100);
    camera.position.sub(controls.target).setLength(distance).add(controls.target);
    controls.update();
}

// ---- Objects of the map ----

function setObjects(objects) {
    const ids = new Set(objects.map(object => object.id));
    for (const marker of [...markers.values()]) {
        if (!ids.has(marker.id)) {
            removeMarker(marker);
        }
    }

    for (const object of objects) {
        const marker = markers.get(object.id) ?? createMarker(object.id);
        marker.position = new THREE.Vector3().fromArray(object.position);
        marker.comment = object.comment;
        marker.image = object.image;
        setSize(marker, object.width, object.height);
        if (marker.live !== object.live) {
            marker.live = object.live;
            marker.version = '';
            showPicture(marker, null);
        } else if (!marker.pictureUrl) {
            showPicture(marker, null);
        }
        setTitle(marker, '');
    }
    requestRender();
}

function createMarker(id) {
    const root = document.createElement('div');
    root.className = 'marker';
    const button = document.createElement('button');
    button.type = 'button';
    const image = document.createElement('img');
    image.alt = '';
    image.draggable = false;
    button.append(image);
    root.append(button);
    element('markers').append(root);

    const marker = { id, root, button, img: image, live: false, version: '', pictureUrl: null, busy: false };
    markers.set(id, marker);

    button.addEventListener('click', () => {
        if (!editable) {
            send({ type: 'click', id });
        }
    });
    button.addEventListener('pointerdown', event => startDrag(marker, button, event, moveMarker));
    // The middle of the bottom edge is fixed to the model, so the upper corners can follow the mouse.
    for (const [side, direction] of [['left', -1], ['right', 1]]) {
        const corner = document.createElement('span');
        corner.className = `size ${side}`;
        corner.addEventListener('pointerdown', event => startDrag(marker, corner, event,
            (_, start, deltaX, deltaY) => resizeMarker(marker, start, deltaX * direction, deltaY)));
        root.append(corner);
    }
    root.addEventListener('contextmenu', event => {
        event.preventDefault();
        if (editable) {
            const ratio = window.devicePixelRatio;
            send({ type: 'menu', id, x: Math.round(event.clientX * ratio), y: Math.round(event.clientY * ratio) });
        }
    });
    // The marker must not stop the zooming of the model below it.
    root.addEventListener('wheel', event => {
        event.preventDefault();
        canvas.dispatchEvent(new WheelEvent('wheel', event));
    }, { passive: false });
    return marker;
}

function removeMarker(marker) {
    releasePicture(marker);
    marker.root.remove();
    markers.delete(marker.id);
}

function setSize(marker, width, height) {
    marker.width = Math.max(MIN_MARKER_SIZE, width);
    marker.height = Math.max(MIN_MARKER_SIZE, height);
    marker.root.style.width = `${marker.width}px`;
    marker.root.style.height = `${marker.height}px`;
}

function setTitle(marker, message) {
    marker.button.title = [marker.comment, message, editable ? texts.moving : null].filter(text => text).join('\n');
    marker.button.setAttribute('aria-label', marker.comment || texts.object || '');
}

function placeMarkers() {
    const width = canvas.clientWidth;
    const height = canvas.clientHeight;
    const point = new THREE.Vector3();
    for (const marker of markers.values()) {
        point.copy(marker.position).project(camera);
        marker.visible = Boolean(model) && point.z > -1 && point.z < 1 && Math.abs(point.x) < 1.5 && Math.abs(point.y) < 1.5;
        marker.root.style.display = marker.visible ? '' : 'none';
        if (marker.visible) {
            marker.x = (point.x + 1) / 2 * width;
            marker.y = (1 - point.y) / 2 * height;
            marker.root.style.transform = `translate(-50%, -100%) translate(${marker.x}px, ${marker.y}px)`;
            // The corners can be reached when the top of the object is out of the window too.
            marker.root.style.setProperty('--hidden', `${Math.max(0, marker.root.offsetHeight - marker.y)}px`);
            // The nearer one is in front.
            marker.root.style.zIndex = Math.round((1 - point.z) * 1e6);
        }
    }
}

/**
 * The place that is seen at a point of the window: on the model, or next to it on the ground (as low as the bottom of the model).
 * Where there is no ground either, and always when it is lifted: in the vertical plane of the given place. Null when it would be too far.
 */
function findPlace(x, y, reference, lifted) {
    if (!model) {
        return null;
    }

    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(new THREE.Vector2(x / canvas.clientWidth * 2 - 1, 1 - y / canvas.clientHeight * 2), camera);
    if (!lifted) {
        const point = raycaster.intersectObject(model, true)[0]?.point
            ?? findInPlane(raycaster.ray, new THREE.Plane(new THREE.Vector3(0, 1, 0), -modelBounds.min.y));
        if (point) {
            return point;
        }
    }

    const normal = camera.getWorldDirection(new THREE.Vector3());
    if (Math.hypot(normal.x, normal.z) > 0.1) {
        normal.setY(0).normalize();
    }
    return findInPlane(raycaster.ray, new THREE.Plane().setFromNormalAndCoplanarPoint(normal, reference));
}

function findInPlane(ray, plane) {
    const point = ray.intersectPlane(plane, new THREE.Vector3());
    return point && point.distanceTo(modelBounds.getCenter(new THREE.Vector3())) <= modelRadius * MAX_OBJECT_DISTANCE ? point : null;
}

/** Finds the place of a new object: the given point of the window or its center. */
function pick(x, y) {
    if (!model) {
        return;
    }

    const ratio = window.devicePixelRatio;
    const center = modelBounds.getCenter(new THREE.Vector3());
    const point = (x === null ? findPlace(canvas.clientWidth / 2, canvas.clientHeight / 2, center) : findPlace(x / ratio, y / ratio, center)) ?? center;
    send({ type: 'picked', position: point.toArray() });
}

// ---- Editing ----

function startDrag(marker, target, event, drag) {
    if (!editable || event.button !== 0) {
        return;
    }

    const start = { pointerX: event.clientX, pointerY: event.clientY, x: marker.x, y: marker.y, width: marker.width, height: marker.height, position: marker.position.clone() };
    let last = null;
    let changed = false;
    const step = () => {
        if (last) {
            changed = drag(marker, start, last.clientX - start.pointerX, last.clientY - start.pointerY, last.shiftKey) || changed;
            last = null;
        }
    };
    const move = moveEvent => {
        if (!last) {
            requestAnimationFrame(step);
        }
        last = moveEvent;
    };
    const end = () => {
        target.removeEventListener('pointermove', move);
        target.removeEventListener('pointerup', end);
        target.removeEventListener('pointercancel', end);
        step();
        if (changed) {
            send({ type: 'changed', id: marker.id, position: marker.position.toArray(), width: Math.round(marker.width), height: Math.round(marker.height) });
        }
    };
    target.setPointerCapture(event.pointerId);
    target.addEventListener('pointermove', move);
    target.addEventListener('pointerup', end);
    target.addEventListener('pointercancel', end);
}

/** With Shift it is lifted from the surface of the model or from the ground. */
function moveMarker(marker, start, deltaX, deltaY, lifted) {
    const point = findPlace(start.x + deltaX, start.y + deltaY, start.position, lifted);
    if (point) {
        marker.position.copy(point);
        requestRender();
    }
    return Boolean(point);
}

function resizeMarker(marker, start, deltaX, deltaY) {
    // Both sides move, so the width changes twice as much as the place of the corner.
    setSize(marker, start.width + 2 * deltaX, start.height - deltaY);
    requestRender();
    return true;
}

// ---- Live pictures ----

function showPicture(marker, url) {
    releasePicture(marker);
    marker.pictureUrl = url;
    const source = url ?? marker.image;
    marker.root.classList.toggle('live', Boolean(url));
    marker.root.classList.toggle('image', !url && Boolean(source));
    marker.img.hidden = !source;
    if (source) {
        marker.img.src = source;
    } else {
        marker.img.removeAttribute('src');
    }
}

function releasePicture(marker) {
    if (marker.pictureUrl) {
        URL.revokeObjectURL(marker.pictureUrl);
        marker.pictureUrl = null;
    }
}

async function refreshPicture(marker) {
    if (!marker.live || !marker.visible || marker.busy) {
        return;
    }

    marker.busy = true;
    let url = null;
    try {
        const response = await fetch(`picture/${encodeURIComponent(marker.id)}?version=${marker.version}`);
        const version = response.headers.get('X-Version') ?? '';
        if (version !== marker.version) {
            if (response.status === 200) {
                url = URL.createObjectURL(await response.blob());
                // Decoded first, so the previous picture stays until the new one can be painted.
                const image = new Image();
                image.src = url;
                await image.decode();
            }
            if (marker.live && markers.get(marker.id) === marker) {
                marker.version = version;
                showPicture(marker, url);
                url = null;
                setTitle(marker, decodeURIComponent(response.headers.get('X-Message') ?? ''));
            }
        }
    } catch {
        // A damaged picture: the next one is shown.
    } finally {
        if (url) {
            URL.revokeObjectURL(url);
        }
        marker.busy = false;
    }
}

// ---- Page ----

function showMessage(text) {
    element('message').textContent = text ?? '';
}

function setTexts() {
    for (const [id, text] of [['resetView', texts.resetView], ['zoomOut', texts.zoomOut], ['zoomIn', texts.zoomIn], ['zoom', texts.zoom]]) {
        element(id).title = text;
        element(id).setAttribute('aria-label', text);
    }
}

element('resetView').addEventListener('click', frameModel);
element('zoomOut').addEventListener('click', () => zoomTo(Number(zoom.value) - 5));
element('zoomIn').addEventListener('click', () => zoomTo(Number(zoom.value) + 5));
zoom.addEventListener('input', () => zoomTo(Number(zoom.value)));

host?.addEventListener('message', event => {
    const message = event.data;
    switch (message.type) {
        case 'start':
            texts = message.texts;
            setTexts();
            break;
        case 'model':
            editable = message.editable;
            document.body.classList.toggle('editable', editable);
            markers.forEach(marker => setTitle(marker, ''));
            loadModel(message.version);
            break;
        case 'clear':
            loadCount++;
            removeModel();
            showMessage('');
            break;
        case 'objects':
            setObjects(message.objects);
            break;
        case 'pick':
            pick(message.x, message.y);
            break;
    }
});

try {
    initialize();
    setInterval(() => markers.forEach(refreshPicture), PICTURE_REFRESH_INTERVAL);
    send({ type: 'ready' });
} catch (error) {
    showMessage('WebGL is not available.');
    send({ type: 'failed', message: String(error?.message ?? error) });
}
