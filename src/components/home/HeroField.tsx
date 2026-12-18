"use client";

import { useEffect, useRef } from "react";

const GAP = 22; // grid spacing, matches the CSS dot grid
const LENS = 150; // radius of influence around the cursor, px
const PUSH = 0.22; // how far dots are pushed outward at the centre (fisheye)
const GROW = 0.8; // extra dot radius at the centre, as a multiple of the base

/**
 * The hero background: a dot grid that fades out at its edges. With a mouse,
 * the grid is drawn on a canvas and bulges under the cursor like a magnifying
 * glass: nearby dots spread outward and swell, with no visible lens edge.
 * Touch screens and reduced motion keep the plain CSS grid.
 */
export function HeroField() {
  const fieldRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const field = fieldRef.current;
    const canvas = canvasRef.current;
    const section = field?.parentElement;
    if (!field || !canvas || !section) return;
    if (window.matchMedia("(pointer: coarse), (hover: none), (prefers-reduced-motion: reduce)").matches) return;
    const ctx = canvas.getContext("2d");
    if (!ctx) return;

    let width = 0;
    let height = 0;
    let frame = 0;
    const target = { x: -9999, y: -9999, on: 0 };
    const pos = { x: -9999, y: -9999, on: 0 };

    const resize = () => {
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      width = field.clientWidth;
      height = field.clientHeight;
      canvas.width = Math.round(width * dpr);
      canvas.height = Math.round(height * dpr);
      canvas.style.width = `${width}px`;
      canvas.style.height = `${height}px`;
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      draw();
    };

    const draw = () => {
      ctx.clearRect(0, 0, width, height);
      const strength = pos.on;
      for (let y = GAP / 2; y < height; y += GAP) {
        for (let x = GAP / 2; x < width; x += GAP) {
          let px = x;
          let py = y;
          let r = 1.1;
          let alpha = 0.14;
          const dx = x - pos.x;
          const dy = y - pos.y;
          const d = Math.hypot(dx, dy);
          if (strength > 0 && d < LENS) {
            const t = 1 - d / LENS;
            const e = t * t * (3 - 2 * t) * strength; // smooth, zero at the lens edge
            px = pos.x + dx * (1 + PUSH * e);
            py = pos.y + dy * (1 + PUSH * e);
            r = 1.1 * (1 + GROW * e);
            alpha = 0.14 + 0.18 * e;
          }
          ctx.fillStyle = `rgba(18,26,51,${alpha})`;
          ctx.beginPath();
          ctx.arc(px, py, r, 0, Math.PI * 2);
          ctx.fill();
        }
      }
    };

    const tick = () => {
      // Ease position and strength so the bulge glides in, follows and fades out.
      pos.x += (target.x - pos.x) * 0.18;
      pos.y += (target.y - pos.y) * 0.18;
      pos.on += (target.on - pos.on) * 0.12;
      draw();
      const moving =
        Math.abs(target.x - pos.x) + Math.abs(target.y - pos.y) > 0.3 || Math.abs(target.on - pos.on) > 0.005;
      frame = moving ? requestAnimationFrame(tick) : 0;
    };
    const wake = () => {
      if (!frame) frame = requestAnimationFrame(tick);
    };

    const onMove = (e: PointerEvent) => {
      if (e.pointerType !== "mouse") return;
      const r = field.getBoundingClientRect();
      target.x = e.clientX - r.left;
      target.y = e.clientY - r.top;
      if (pos.on < 0.01) {
        pos.x = target.x;
        pos.y = target.y;
      }
      target.on = 1;
      wake();
    };
    const onLeave = () => {
      target.on = 0;
      wake();
    };

    field.classList.add("is-live");
    const ro = new ResizeObserver(resize);
    ro.observe(field);
    resize();
    section.addEventListener("pointermove", onMove);
    section.addEventListener("pointerleave", onLeave);
    return () => {
      ro.disconnect();
      section.removeEventListener("pointermove", onMove);
      section.removeEventListener("pointerleave", onLeave);
      cancelAnimationFrame(frame);
      field.classList.remove("is-live");
    };
  }, []);

  return (
    <div ref={fieldRef} aria-hidden className="hero-field pointer-events-none absolute inset-x-0 top-0 h-[46rem] overflow-hidden">
      <div className="hero-field__dots" />
      <canvas ref={canvasRef} className="absolute inset-0" />
    </div>
  );
}
