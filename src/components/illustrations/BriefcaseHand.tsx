/**
 * Spot illustration: a hand lifting a gold briefcase inside the rotation
 * arrows. Flat shapes in the brand colours, drawn for Job Rotator.
 */
export function BriefcaseHand({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      {/* tilted paper backdrop */}
      <path d="M30 60 L204 40 L218 196 L20 204 Z" fill="#e9ebf0" />
      <path d="M30 60 L204 40 L210 104 Q118 128 24 122 Z" fill="#dde2ee" />
      {/* rotation arrows around the case */}
      <g
        fill="none"
        stroke="#1b3a9a"
        strokeWidth="6.5"
        strokeLinecap="round"
        strokeLinejoin="round"
      >
        <path d="M44 150 A80 80 0 0 1 86 66" />
        <path d="M72 64 L88 65 L86 81" />
        <path d="M206 120 A80 80 0 0 1 150 204" />
        <path d="M166 206 L149 205 L152 189" />
      </g>
      {/* sleeve, cuff */}
      <path d="M108 -6 L150 -6 L146 62 L112 62 Z" fill="#1b3a9a" />
      <rect x="110" y="56" width="38" height="12" rx="3" fill="#142c78" />
      {/* handle */}
      <path
        d="M106 118 L106 104 Q106 96 114 96 L142 96 Q150 96 150 104 L150 118"
        fill="none"
        stroke="#7a5200"
        strokeWidth="6"
      />
      {/* fist around the handle */}
      <path
        d="M113 66 L145 66 Q153 66 153 76 L153 100 Q153 108 145 108 L113 108 Q105 108 105 100 L105 76 Q105 66 113 66 Z"
        fill="#c98b5e"
      />
      <g stroke="#a86d43" strokeWidth="2.2" strokeLinecap="round">
        <path d="M117 92 L117 106" />
        <path d="M128 92 L128 106" />
        <path d="M139 92 L139 106" />
      </g>
      <path
        d="M105 80 Q96 84 100 94 Q104 100 114 96 L118 90 Z"
        fill="#b67a4f"
      />
      {/* case */}
      <rect x="80" y="114" width="96" height="66" rx="10" fill="#d9a832" />
      <rect x="80" y="114" width="96" height="26" rx="10" fill="#e8bd52" />
      <rect x="80" y="134" width="96" height="7" fill="#c4932a" />
      <rect x="120" y="129" width="16" height="16" rx="3.5" fill="#7a5200" />
      {/* sparkles */}
      <path
        d="M190 66 l4 10 l10 4 l-10 4 l-4 10 l-4 -10 l-10 -4 l10 -4 z"
        fill="#d9a832"
      />
      <path
        d="M48 182 l2.5 6 l6 2.5 l-6 2.5 l-2.5 6 l-2.5 -6 l-6 -2.5 l6 -2.5 z"
        fill="#1b3a9a"
        opacity=".5"
      />
    </svg>
  );
}
