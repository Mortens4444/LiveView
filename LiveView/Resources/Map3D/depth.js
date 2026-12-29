// A camera picture as a surface (see Depth3DView.cs): every pixel of the depth map is a point in the space, and the picture is stretched over them.
// The page gets everything from LiveView (no network): the picture as depth/picture.jpg, the distances as depth/depths.bin, the rest in messages.
import * as THREE from 'three';
import { OrbitControls } from './three/jsm/controls/OrbitControls.js';

// Two neighbours belong to different things when one of them is so many times as far as the other: the surface is cut between them.
const MAX_STEP = { measured: 1.06, estimated: 1.12 };
const ZOOM_STEP = 0.8;
// A click may move the mouse a little.
const MAX_CLICK_MOVE = 4;

const element = id => document.getElementById(id);
const canvas = element('canvas');
const strength = element('strength');
const host = window.chrome?.webview;
const send = message => host?.postMessage(message);

let texts = {};
let depth = null;
let depths = null;
let middle = 1;
let mesh = null;
let line = null;
let selected = [];
let labels = [];
let loadCount = 0;
let renderPending = false;

const scene = new THREE.Scene();
const camera = new THREE.PerspectiveCamera(50, 1, 0.01, 1000);
let renderer;
let controls;

function initialize() {
    renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: true });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    controls = new OrbitControls(camera, canvas);
    controls.zoomToCursor = true;
    // There is nothing behind the surface.
    controls.minAzimuthAngle = -1.4;
    controls.maxAzimuthAngle = 1.4;
    controls.addEventListener('change', requestRender);
    new ResizeObserver(resize).observe(document.body);
    resize();
}

function resize() {
    const width = document.body.clientWidth;
    const height = document.body.clientHeight;
    if (width > 0 && height > 0) {
        renderer.setSize(width, height, false);
        camera.aspect = width / height;
        setAngle();
        requestRender();
    }
}

function requestRender() {
    if (!renderPending) {
        renderPending = true;
        requestAnimationFrame(() => {
            renderPending = false;
            renderer.render(scene, camera);
            placeLabels();
        });
    }
}

// ---- Surface ----

async function loadDepth(message) {
    const count = ++loadCount;
    const [picture, content] = await Promise.all([
        fetch(`depth/picture.jpg?version=${message.version}`).then(response => response.blob()).then(createImageBitmap),
        fetch(`depth/depths.bin?version=${message.version}`).then(response => response.arrayBuffer())
    ]);
    if (count !== loadCount) {
        picture.close();
        return;
    }

    const isSameSize = depth?.width === message.width && depth.height === message.height && depth.isMeasured === message.isMeasured;
    depth = message;
    depths = new Float32Array(content);
    if (!isSameSize) {
        createMesh();
        select([]);
    }

    showPicture(picture);
    middle = getMiddle();
    build();
    if (!isSameSize) {
        resetView();
    }

    element('strengthLabel').hidden = depth.isMeasured;
    element('tools').hidden = false;
    requestRender();
}

function createMesh() {
    if (mesh) {
        scene.remove(mesh);
        mesh.geometry.dispose();
        closeTexture();
        mesh.material.dispose();
    }

    const { width, height } = depth;
    const places = new Float32Array(2 * width * height);
    for (let y = 0, i = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            places[i++] = (x + 0.5) / width;
            places[i++] = (y + 0.5) / height;
        }
    }

    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(new Float32Array(3 * width * height), 3));
    geometry.setAttribute('uv', new THREE.BufferAttribute(places, 2));
    geometry.setIndex(new THREE.BufferAttribute(new Uint32Array(6 * (width - 1) * (height - 1)), 1));
    mesh = new THREE.Mesh(geometry, new THREE.MeshBasicMaterial({ side: THREE.DoubleSide }));
    mesh.frustumCulled = false;
    scene.add(mesh);
}

function closeTexture() {
    const texture = mesh.material.map;
    texture?.dispose();
    texture?.source.data.close();
}

function showPicture(picture) {
    closeTexture();
    const texture = new THREE.Texture(picture);
    texture.flipY = false;
    texture.colorSpace = THREE.SRGBColorSpace;
    texture.anisotropy = renderer.capabilities.getMaxAnisotropy();
    texture.needsUpdate = true;
    mesh.material.map = texture;
    mesh.material.needsUpdate = true;
}

/** The usual distance of what is in the middle of the picture: the surface is turned around that. */
function getMiddle() {
    const { width, height } = depth;
    const isInMiddle = index => Math.abs(index % width / width - 0.5) < 0.2 && Math.abs(index / width / height - 0.5) < 0.2;
    const known = depths.map(Math.abs).filter(value => value !== 0);
    const middles = depths.map(Math.abs).filter((value, index) => value !== 0 && isInMiddle(index));
    const values = (middles.length ? middles : known).sort();
    return values.length ? values[values.length >> 1] : 1;
}

/** Puts the points in their places. An estimated depth is only relative, so it can be made weaker or stronger. */
function build() {
    const { width, height, focalLength, centerX, centerY } = depth;
    const power = depth.isMeasured ? 1 : Number(strength.value);
    const positions = mesh.geometry.getAttribute('position');
    const index = mesh.geometry.getIndex();
    for (let y = 0, i = 0; y < height; y++) {
        for (let x = 0; x < width; x++, i++) {
            const distance = power === 1 ? Math.abs(depths[i]) : middle * Math.pow(Math.abs(depths[i]) / middle, power);
            positions.array[3 * i] = (x + 0.5 - centerX) / focalLength * distance;
            positions.array[3 * i + 1] = (centerY - y - 0.5) / focalLength * distance;
            positions.array[3 * i + 2] = -distance;
        }
    }

    let count = 0;
    const maxStep = depth.isMeasured ? MAX_STEP.measured : MAX_STEP.estimated;
    const add = (a, b, c) => {
        const [first, second, third] = [Math.abs(depths[a]), Math.abs(depths[b]), Math.abs(depths[c])];
        const nearest = Math.min(first, second, third);
        if (nearest > 0 && Math.max(first, second, third) < nearest * maxStep) {
            index.array[count++] = a;
            index.array[count++] = b;
            index.array[count++] = c;
        }
    };
    for (let y = 0; y < height - 1; y++) {
        for (let x = 0; x < width - 1; x++) {
            const corner = y * width + x;
            add(corner, corner + width, corner + 1);
            add(corner + 1, corner + width, corner + width + 1);
        }
    }

    positions.needsUpdate = true;
    index.needsUpdate = true;
    mesh.geometry.setDrawRange(0, count);
    mesh.geometry.computeBoundingSphere();
    showLabels();
}

/** From the place of the camera the surface looks like the picture. */
function resetView() {
    camera.near = middle * 0.01;
    camera.far = middle * 200;
    controls.minDistance = middle * 0.05;
    controls.maxDistance = middle * 10;
    setAngle();
    camera.position.set(0, 0, 0);
    controls.target.set(0, 0, -middle);
    controls.update();
    requestRender();
}

function setAngle() {
    if (depth) {
        const vertical = Math.max(depth.centerY, depth.height - depth.centerY) / depth.focalLength;
        const horizontal = Math.max(depth.centerX, depth.width - depth.centerX) / depth.focalLength;
        camera.fov = THREE.MathUtils.radToDeg(2 * Math.atan(Math.max(vertical, horizontal / camera.aspect)));
    }

    camera.updateProjectionMatrix();
}

function zoomBy(factor) {
    const distance = THREE.MathUtils.clamp(controls.getDistance() * factor, controls.minDistance, controls.maxDistance);
    camera.position.sub(controls.target).setLength(distance).add(controls.target);
    controls.update();
}

// ---- Distances: of a point from the camera, and of two points from each other ----

function pick(event) {
    const size = canvas.getBoundingClientRect();
    const place = new THREE.Vector2(2 * (event.clientX - size.left) / size.width - 1, 1 - 2 * (event.clientY - size.top) / size.height);
    const ray = new THREE.Raycaster();
    ray.setFromCamera(place, camera);
    const hit = ray.intersectObject(mesh)[0];
    if (!hit) {
        select([]);
        return;
    }

    // The nearest corner of the triangle: it stays on the same thing when the next picture arrives.
    const nearest = [hit.face.a, hit.face.b, hit.face.c].map(index => ({ index, distance: getPoint(index).distanceTo(hit.point) })).sort((a, b) => a.distance - b.distance)[0];
    select(selected.length === 1 ? [selected[0], nearest.index] : [nearest.index]);
}

function select(indexes) {
    selected = indexes;
    showLabels();
    requestRender();
}

const getPoint = index => new THREE.Vector3().fromBufferAttribute(mesh.geometry.getAttribute('position'), index);

/** A place that only the model has estimated gets a sign. */
const format = (distance, indexes) => `${indexes.some(index => depths[index] < 0) ? '≈ ' : ''}${distance.toFixed(2)} m`;

function showLabels() {
    element('labels').replaceChildren();
    labels = [];
    if (line) {
        scene.remove(line);
        line.geometry.dispose();
        line.material.dispose();
        line = null;
    }

    const known = selected.filter(index => depths[index] !== 0);
    for (const index of known) {
        addLabel('point', getPoint(index), format(getPoint(index).length(), [index]));
    }

    if (known.length === 2) {
        const [first, second] = known.map(getPoint);
        line = new THREE.Line(new THREE.BufferGeometry().setFromPoints([first, second]), new THREE.LineBasicMaterial({ color: 0xffd700, depthTest: false }));
        line.renderOrder = 1;
        scene.add(line);
        addLabel('distance', first.clone().add(second).multiplyScalar(0.5), format(first.distanceTo(second), known));
    }
}

function addLabel(className, position, text) {
    const root = document.createElement('div');
    root.className = className;
    const content = document.createElement('span');
    content.textContent = text;
    root.append(content);
    element('labels').append(root);
    labels.push({ root, position });
}

function placeLabels() {
    for (const { root, position } of labels) {
        const place = position.clone().project(camera);
        root.hidden = place.z > 1;
        root.style.transform = `translate(${(place.x + 1) / 2 * canvas.clientWidth}px, ${(1 - place.y) / 2 * canvas.clientHeight}px)`;
    }
}

// ---- Page ----

function setTexts() {
    for (const id of ['resetView', 'zoomOut', 'zoomIn', 'strength']) {
        element(id).title = texts[id];
        element(id).setAttribute('aria-label', texts[id]);
    }

    element('strengthLabel').firstElementChild.textContent = texts.strength;
}

element('resetView').addEventListener('click', resetView);
element('zoomOut').addEventListener('click', () => zoomBy(1 / ZOOM_STEP));
element('zoomIn').addEventListener('click', () => zoomBy(ZOOM_STEP));
strength.addEventListener('input', () => {
    build();
    requestRender();
});

let pressed = null;
canvas.addEventListener('pointerdown', event => {
    pressed = event.button === 0 ? event : null;
});
canvas.addEventListener('pointerup', event => {
    if (pressed && depth?.isMeasured && Math.hypot(event.clientX - pressed.clientX, event.clientY - pressed.clientY) <= MAX_CLICK_MOVE) {
        pick(event);
    }
    pressed = null;
});

host?.addEventListener('message', event => {
    const message = event.data;
    switch (message.type) {
        case 'start':
            texts = message.texts;
            setTexts();
            break;
        case 'depth':
            loadDepth(message).catch(error => {
                element('message').textContent = String(error?.message ?? error);
            });
            break;
    }
});

try {
    initialize();
    send({ type: 'ready' });
} catch (error) {
    element('message').textContent = 'WebGL is not available.';
}
