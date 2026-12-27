const script = [...document.scripts].find((s) => s.src === import.meta.url);
const opt = (name, def) => Number(script?.dataset[name] ?? def);
const load = (name) => Object.assign(new Image(), { src: new URL(`frames/${name}.webp`, import.meta.url).href });
const frames = Array.from({ length: 33 }, (_, i) => load(`frame_${i}`));
const mids = Array.from({ length: 32 }, (_, i) => load(`mid_${i}`));

const G = 1.2128;
const DX = -737.6;
const DY = -25.5;

function planRun(W, V) {
	const want = (opt('size', 15) / 100) * (V / 420);
	let n = 0;
	let s;
	while (true) {
		const gn = G ** n;
		s = W / (1280 - 140 * gn - (DX * (gn - 1)) / (G - 1));
		if (s <= want || n >= 6) break;
		n++;
	}
	const gn = G ** n;
	const bottom = s * (530 * gn + (DY * (gn - 1)) / (G - 1));
	const ox = W - 1280 * s;
	const oy = (V - 50 * s - bottom) / 2;

	const seq = [];
	for (let i = 1; i < 14; i++) seq.push([i, 0]);
	for (let k = 0; k < n; k++) for (let i = 14; i < 24; i++) seq.push([i, k]);
	for (let i = 14; i < 33; i++) seq.push([i, n]);

	return seq.flatMap(([i, k], t) => {
		const gk = G ** k;
		const sk = (gk - 1) / (G - 1);
		const at = { scale: s * gk, x: ox + s * DX * sk, y: oy + s * DY * sk };
		const next = seq[t + 1]?.[0];
		if (!next) return [{ img: frames[i], ...at }];
		return [{ img: frames[i], ...at }, { img: mids[next < i ? 0 : i], ...at }];
	});
}

function runSkeleton() {
	const steps = planRun(innerWidth, innerHeight);
	const canvas = document.createElement('canvas');
	canvas.width = 1280;
	canvas.height = 530;
	canvas.style.cssText = `position:fixed;top:0;left:0;z-index:${opt('z', -10)};width:1280px;max-width:none;transform-origin:top left;pointer-events:none`;
	const ctx = canvas.getContext('2d');
	const rate = (opt('fps', 40) * 2) / 1000;
	let start;
	let last = -1;
	const draw = (now) => {
		start ??= now;
		const tick = Math.round((now - start) * rate);
		if (tick >= steps.length) return canvas.remove();
		if (tick !== last) {
			const { img, x, y, scale } = steps[(last = tick)];
			ctx.clearRect(0, 0, 1280, 530);
			if (img.complete && img.naturalWidth) ctx.drawImage(img, 0, 0);
			canvas.style.transform = `translate(${x}px, ${y}px) scale(${scale})`;
		}
		requestAnimationFrame(draw);
	};
	document.body.append(canvas);
	requestAnimationFrame(draw);
}

window.runSkeleton = runSkeleton;
setInterval(() => {
	if (Math.random() < opt('chance', 1 / 1000)) runSkeleton();
}, 1000);
