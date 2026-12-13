// FFglitch motion-vector script for the VideoGlitch node, run by ffedit as
//   ffedit -i - -f mv -s mv_glitch.js -sp '{"params_file": "..."}' -o -
// The input is MPEG-2 encoded without keyframes or intra blocks, so edited motion
// never gets corrected: the picture smears along whatever motion we give it.
// Godot rewrites params_file whenever a value changes; it's re-read every frame.

import * as std from "std";

let paramsFile = null;
let params = {
    scale_x: 1.0,   // multiply horizontal motion
    scale_y: 1.0,   // multiply vertical motion
    drift_x: 0.0,   // pixels added to horizontal motion every frame
    drift_y: 0.0,   // pixels added to vertical motion every frame
    jitter: 0.0,    // random pixels added per macroblock
    hold: 0,        // 1: reuse the last held frame's motion instead of the new one
    swap: 0,        // 1: swap horizontal and vertical motion
};
let lastText = null;
let held = null;    // motion vectors kept for Hold, as [row][col] = [x, y]

export function setup(args)
{
    args.features = [ "mv" ];
    if ( args.params && args.params.params_file )
        paramsFile = args.params.params_file;
}

function readParams()
{
    if ( paramsFile === null )
        return;
    // loadFile returns null if the file is missing or being replaced: keep the old values
    const text = std.loadFile(paramsFile);
    if ( text === null || text === lastText )
        return;
    lastText = text;
    try
    {
        const p = JSON.parse(text);
        for ( const key in params )
            if ( typeof p[key] === "number" )
                params[key] = p[key];
    }
    catch ( e )
    {
        // half-written file: try again next frame
    }
}

export function glitch_frame(frame)
{
    readParams();
    const fwd = frame.mv?.forward;
    if ( !fwd )
        return;
    // Pushed-out values would otherwise fail ffedit's range check; clamp them instead
    frame.mv.overflow = "truncate";

    // MPEG-2 motion vectors are in half pixels
    const dx = params.drift_x * 2;
    const dy = params.drift_y * 2;
    const jitter = params.jitter * 2;
    const swap = params.swap >= 0.5;
    const hold = params.hold >= 0.5;
    if ( !hold )
        held = null;

    const rows = fwd.length;
    let keep = hold && held === null ? [] : null;
    for ( let r = 0; r < rows; r++ )
    {
        const row = fwd[r];
        const cols = row.length;
        if ( keep ) keep.push(new Array(cols));
        for ( let c = 0; c < cols; c++ )
        {
            const mv = row[c];
            if ( !mv )
                continue;
            if ( hold && held !== null )
            {
                const h = held[r]?.[c];
                if ( h ) { mv[0] = h[0]; mv[1] = h[1]; }
                continue;
            }
            let x = mv[0] * params.scale_x + dx;
            let y = mv[1] * params.scale_y + dy;
            if ( jitter > 0 )
            {
                x += (Math.random() * 2 - 1) * jitter;
                y += (Math.random() * 2 - 1) * jitter;
            }
            if ( swap ) { const t = x; x = y; y = t; }
            mv[0] = Math.round(x);
            mv[1] = Math.round(y);
            if ( keep ) keep[r][c] = [ mv[0], mv[1] ];
        }
    }
    if ( keep )
        held = keep;
}
