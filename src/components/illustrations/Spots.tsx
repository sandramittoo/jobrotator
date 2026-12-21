/**
 * Spot illustrations in the same flat style as {@link BriefcaseHand}: a tilted
 * paper backdrop, royal blue and gold shapes, and a sparkle or two.
 * All are decorative, so screen readers skip them.
 */

const BLUE = "#1b3a9a";
const NAVY = "#142c78";
const GOLD = "#d9a832";
const GOLD_LIGHT = "#e8bd52";
const GOLD_DARK = "#c4932a";
const BROWN = "#7a5200";

function Backdrop() {
  return (
    <>
      <path d="M30 60 L204 40 L218 196 L20 204 Z" fill="#e9ebf0" />
      <path d="M30 60 L204 40 L210 104 Q118 128 24 122 Z" fill="#dde2ee" />
    </>
  );
}

function Sparkle({ x, y, size = 1, fill = GOLD, opacity }: { x: number; y: number; size?: number; fill?: string; opacity?: number }) {
  return (
    <path
      transform={`translate(${x} ${y}) scale(${size})`}
      d="M0 -14 l4 10 l10 4 l-10 4 l-4 10 l-4 -10 l-10 -4 l10 -4 z"
      fill={fill}
      opacity={opacity}
    />
  );
}

/** A certificate with a gold seal and ribbons. */
export function CertificateSeal({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      <g transform="rotate(-5 116 112)">
        <rect x="44" y="56" width="148" height="108" rx="7" fill="#fff" />
        <rect x="52" y="64" width="132" height="92" rx="4" fill="none" stroke="#dde2ee" strokeWidth="2.5" />
        <rect x="74" y="80" width="88" height="9" rx="4.5" fill={BLUE} />
        <g fill="#c9cfdd">
          <rect x="66" y="100" width="104" height="5" rx="2.5" />
          <rect x="66" y="112" width="84" height="5" rx="2.5" />
          <rect x="66" y="136" width="44" height="4" rx="2" />
        </g>
      </g>
      {/* ribbons, then the seal */}
      <path d="M150 162 L142 202 L154 194 L162 204 L168 166 Z" fill={BLUE} />
      <path d="M176 162 L188 198 L174 192 L168 202 L160 166 Z" fill={NAVY} />
      <circle cx="164" cy="152" r="26" fill={GOLD} />
      <circle cx="164" cy="152" r="19" fill={GOLD_LIGHT} />
      <circle cx="164" cy="152" r="19" fill="none" stroke={GOLD_DARK} strokeWidth="2.5" strokeDasharray="3 4" />
      <path d="M155 152 L161 158 L174 145" fill="none" stroke={BROWN} strokeWidth="5" strokeLinecap="round" strokeLinejoin="round" />
      <Sparkle x={206} y={46} />
      <Sparkle x={40} y={186} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** A magnifying glass over an empty clipboard, or a bookmark on a card for the saved list. */
export function EmptySearch({ saved = false, className }: { saved?: boolean; className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      {/* clipboard */}
      <rect x="62" y="44" width="104" height="138" rx="9" fill={BROWN} />
      <rect x="70" y="56" width="88" height="118" rx="5" fill="#fff" />
      <rect x="94" y="36" width="40" height="18" rx="5" fill={BLUE} />
      <rect x="104" y="32" width="20" height="8" rx="4" fill={NAVY} />
      <g fill="none" stroke="#c9cfdd" strokeWidth="5" strokeLinecap="round" strokeDasharray="10 9">
        <path d="M82 80 L146 80" />
        <path d="M82 100 L134 100" />
        <path d="M82 120 L140 120" />
      </g>
      {saved ? (
        <>
          {/* bookmark ribbon with a star */}
          <path d="M146 92 L188 92 L188 168 L167 152 L146 168 Z" fill={BLUE} />
          <path d="M146 92 L188 92 L188 104 L146 104 Z" fill={NAVY} />
          <path transform="translate(167 126) scale(.9)" d="M0 -14 l4 10 l10 4 l-10 4 l-4 10 l-4 -10 l-10 -4 l10 -4 z" fill={GOLD} />
        </>
      ) : (
        <>
          {/* magnifying glass */}
          <path d="M178 168 L204 194" stroke={BLUE} strokeWidth="13" strokeLinecap="round" />
          <circle cx="158" cy="146" r="30" fill="#fff" fillOpacity=".55" />
          <circle cx="158" cy="146" r="30" fill="none" stroke={GOLD} strokeWidth="9" />
          <path d="M142 136 Q146 126 156 124" fill="none" stroke="#fff" strokeWidth="4" strokeLinecap="round" />
        </>
      )}
      <Sparkle x={200} y={58} />
      <Sparkle x={40} y={168} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** A signpost with arrows pointing two ways, for a page that is not there. */
export function Signpost({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      <ellipse cx="120" cy="196" rx="54" ry="8" fill="#d3d8e5" />
      <rect x="113" y="36" width="14" height="162" rx="4" fill={BROWN} />
      <circle cx="120" cy="36" r="8" fill={GOLD} />
      {/* sign to the right */}
      <path d="M86 58 L178 54 L198 72 L180 90 L88 92 Q80 92 80 84 L80 66 Q80 58 86 58 Z" fill={BLUE} />
      <g stroke="#fff" strokeWidth="4.5" strokeLinecap="round" opacity=".9">
        <path d="M96 74 L138 72" />
        <path d="M148 72 L164 71" />
      </g>
      {/* sign to the left */}
      <path d="M154 104 L62 108 L42 126 L60 144 L152 140 Q160 140 160 132 L160 112 Q160 104 154 104 Z" fill={GOLD} />
      <path d="M154 104 L62 108 L48 120 L160 116 L160 112 Q160 104 154 104 Z" fill={GOLD_LIGHT} />
      <g stroke={BROWN} strokeWidth="4.5" strokeLinecap="round" opacity=".7">
        <path d="M76 126 L104 125" />
        <path d="M114 124 L144 123" />
      </g>
      <Sparkle x={200} y={128} />
      <Sparkle x={44} y={64} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** Two speech bubbles: a question and an answer on its way. */
export function QuestionBubbles({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      {/* question */}
      <path d="M48 50 L148 46 Q162 46 162 60 L162 118 Q162 132 148 132 L92 134 L66 156 L70 134 L50 134 Q36 134 36 120 L36 64 Q36 50 48 50 Z" fill={BLUE} />
      <path
        d="M86 76 Q88 62 102 62 Q116 62 116 75 Q116 84 106 89 Q100 92 100 100"
        fill="none"
        stroke="#fff"
        strokeWidth="9"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      <circle cx="100" cy="117" r="5.5" fill="#fff" />
      {/* answer */}
      <path d="M130 116 L196 112 Q208 112 208 124 L208 162 Q208 174 196 174 L188 174 L192 194 L170 175 L132 176 Q120 176 120 164 L120 128 Q120 116 130 116 Z" fill={GOLD} />
      <path d="M130 116 L196 112 Q208 112 208 124 L208 134 L120 138 L120 128 Q120 116 130 116 Z" fill={GOLD_LIGHT} />
      <g fill={BROWN}>
        <circle cx="146" cy="146" r="6" />
        <circle cx="164" cy="145" r="6" />
        <circle cx="182" cy="144" r="6" />
      </g>
      <Sparkle x={196} y={60} />
      <Sparkle x={52} y={186} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** A level balance with a person on each pan: nobody outweighs anyone else. */
export function FairScale({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      <ellipse cx="120" cy="196" rx="50" ry="7" fill="#d3d8e5" />
      {/* stand */}
      <path d="M90 194 L150 194 L142 178 L98 178 Z" fill={NAVY} />
      <rect x="114" y="70" width="12" height="112" rx="4" fill={BLUE} />
      {/* strings */}
      <g stroke="#9aa3bd" strokeWidth="3" strokeLinecap="round">
        <path d="M58 80 L38 132" />
        <path d="M58 80 L78 132" />
        <path d="M182 80 L162 132" />
        <path d="M182 80 L202 132" />
      </g>
      {/* beam, level */}
      <rect x="44" y="70" width="152" height="11" rx="5.5" fill={BLUE} />
      <circle cx="120" cy="74" r="11" fill={GOLD} />
      <circle cx="120" cy="74" r="4.5" fill={BROWN} />
      {/* a person on each pan */}
      <circle cx="58" cy="106" r="8" fill={BLUE} />
      <path d="M44 132 Q44 117 58 117 Q72 117 72 132 Z" fill={BLUE} />
      <circle cx="182" cy="106" r="8" fill={NAVY} />
      <path d="M168 132 Q168 117 182 117 Q196 117 196 132 Z" fill={NAVY} />
      {/* pans */}
      <path d="M32 132 L84 132 Q84 154 58 154 Q32 154 32 132 Z" fill={GOLD} />
      <path d="M32 132 L84 132 L83 138 L33 138 Z" fill={GOLD_LIGHT} />
      <path d="M156 132 L208 132 Q208 154 182 154 Q156 154 156 132 Z" fill={GOLD} />
      <path d="M156 132 L208 132 L207 138 L157 138 Z" fill={GOLD_LIGHT} />
      <Sparkle x={204} y={50} />
      <Sparkle x={38} y={186} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** An open envelope with a letter rising out of it and a gold seal. */
export function Letter({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      {/* open flap and the back of the envelope */}
      <path d="M46 104 L120 58 L194 104 Z" fill={NAVY} />
      <rect x="46" y="100" width="148" height="88" rx="8" fill={NAVY} />
      {/* the letter */}
      <g transform="rotate(-4 120 100)">
        <rect x="64" y="48" width="112" height="104" rx="5" fill="#fff" />
        <rect x="78" y="64" width="54" height="8" rx="4" fill={BLUE} />
        <g fill="#c9cfdd">
          <rect x="78" y="82" width="84" height="5" rx="2.5" />
          <rect x="78" y="94" width="72" height="5" rx="2.5" />
          <rect x="78" y="106" width="80" height="5" rx="2.5" />
        </g>
      </g>
      {/* front pocket */}
      <path d="M46 116 L120 154 L194 116 L194 180 Q194 188 186 188 L54 188 Q46 188 46 180 Z" fill={BLUE} />
      <g stroke={NAVY} strokeWidth="3" strokeLinecap="round" opacity=".55">
        <path d="M50 184 L104 146" />
        <path d="M190 184 L136 146" />
      </g>
      <circle cx="120" cy="158" r="14" fill={GOLD} />
      <circle cx="120" cy="158" r="9" fill="none" stroke={GOLD_DARK} strokeWidth="2" strokeDasharray="3 3" />
      <Sparkle x={204} y={52} />
      <Sparkle x={36} y={70} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** An hourglass with gold sand running: your turn is on its way. */
export function Hourglass({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      <ellipse cx="120" cy="198" rx="54" ry="7" fill="#d3d8e5" />
      {/* glass */}
      <path
        d="M86 46 L154 46 Q154 86 126 108 Q154 130 154 176 L86 176 Q86 130 114 108 Q86 86 86 46 Z"
        fill="#fff"
        stroke="#c9cfdd"
        strokeWidth="2.5"
      />
      {/* sand: what is left on top, the stream, and the pile below */}
      <path d="M95 70 L145 70 Q140 92 120 104 Q100 92 95 70 Z" fill={GOLD} />
      <path d="M95 70 L145 70 L144 76 L96 76 Z" fill={GOLD_LIGHT} />
      <rect x="118.5" y="102" width="3" height="54" rx="1.5" fill={GOLD} />
      <path d="M90 176 Q100 150 120 148 Q140 150 150 176 Z" fill={GOLD} />
      <path d="M104 158 Q112 152 120 151" fill="none" stroke={GOLD_LIGHT} strokeWidth="4" strokeLinecap="round" />
      {/* frame */}
      <g fill={NAVY}>
        <rect x="74" y="44" width="9" height="134" rx="3" />
        <rect x="157" y="44" width="9" height="134" rx="3" />
      </g>
      <rect x="64" y="32" width="112" height="16" rx="6" fill={BLUE} />
      <rect x="64" y="174" width="112" height="16" rx="6" fill={BLUE} />
      <Sparkle x={200} y={70} />
      <Sparkle x={40} y={168} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}

/** A sign hung on a nail with a gold plus: the first opening, ready to post. */
export function HiringSign({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 240 220" aria-hidden className={className}>
      <Backdrop />
      {/* cord over the nail */}
      <path d="M68 92 L120 42 L172 92" fill="none" stroke={GOLD_DARK} strokeWidth="4" strokeLinecap="round" strokeLinejoin="round" />
      <circle cx="120" cy="42" r="7" fill={BROWN} />
      <g transform="rotate(-3 120 132)">
        <rect x="42" y="84" width="156" height="98" rx="10" fill={BLUE} />
        <rect x="42" y="84" width="156" height="14" rx="7" fill={NAVY} />
        <circle cx="68" cy="92" r="4" fill={GOLD} />
        <circle cx="172" cy="92" r="4" fill={GOLD} />
        {/* plus badge and the words, drawn as bars */}
        <circle cx="86" cy="140" r="22" fill={GOLD} />
        <path d="M86 128 L86 152 M74 140 L98 140" stroke={BROWN} strokeWidth="6" strokeLinecap="round" />
        <rect x="120" y="124" width="62" height="10" rx="5" fill="#fff" />
        <rect x="120" y="142" width="46" height="7" rx="3.5" fill="#fff" opacity=".6" />
        <rect x="120" y="155" width="54" height="7" rx="3.5" fill="#fff" opacity=".6" />
      </g>
      <Sparkle x={206} y={60} />
      <Sparkle x={36} y={176} size={0.6} fill={BLUE} opacity={0.5} />
    </svg>
  );
}
