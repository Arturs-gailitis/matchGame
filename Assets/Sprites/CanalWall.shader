Shader "UI/Canal Wall"
{
    Properties
    {
        [PerRendererData] _MainTex ("Wall Cells", 2D) = "black" {}
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            Varyings vert(appdata_img input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.uv = input.texcoord;
                return output;
            }

            float4 UnpackNeighbors(float channel)
            {
                float bits = floor(channel * 255.0 + 0.5);
                return fmod(floor(bits / float4(1, 2, 4, 8)), 2.0);
            }

            float RoundedBox(float2 position, float2 halfExtent, float radius)
            {
                float2 q = abs(position) - halfExtent + radius;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
            }

            float3 Cobblestones(float2 grid, float aa)
            {
                // Offset each course and bend it gently across the whole island.
                float course = grid.y * 8.6 + 0.62 * cos(grid.x * 2.2);
                float row = floor(course);
                float offset = frac(row * 0.5) + 0.12 * sin(row * 1.7);
                float column = grid.x * 5.7 + offset;
                float2 stone = frac(float2(column, course)) - 0.5;
                float tile = RoundedBox(stone, float2(0.472, 0.461), 0.104);
                float variation = frac(sin(dot(float2(floor(column), row), float2(12.49, 37.73))) * 4375.5);
                float3 grout = float3(0.588, 0.550, 0.659);
                float3 face = float3(0.683, 0.637, 0.755) + (variation - 0.5) * 0.08;
                float bevel = smoothstep(-0.15, -0.015, tile);
                face += bevel * (stone.y > 0.0 ? 0.045 : -0.045);
                return lerp(grout, face, 1.0 - smoothstep(-aa * 5.5, aa * 5.5, tile));
            }

            float ContactShadow(float2 p, float4 sides, float4 corners)
            {
                float4 edges = float4(p.x + 0.5, 0.5 - p.x, p.y + 0.5, 0.5 - p.y);
                float4 spread = float4(0.105, 0.044, 0.047, 0.144);
                float4 edgeShadow = saturate(1.0 - edges / spread) * sides;
                float2 corner = 0.5 - abs(p);
                float diagonal = p.y < 0.0 ? (p.x < 0.0 ? corners.x : corners.y)
                                           : (p.x < 0.0 ? corners.z : corners.w);
                float cornerShadow = saturate(1.0 - length(corner + 0.025) / 0.126) * diagonal;
                float shadow = max(cornerShadow, max(max(edgeShadow.x, edgeShadow.y), max(edgeShadow.z, edgeShadow.w)));
                return shadow * shadow * 0.34;
            }

            float4 frag(Varyings input) : SV_Target
            {
                float2 grid = input.uv * _MainTex_TexelSize.zw;
                float aa = max(fwidth(grid.x), fwidth(grid.y)) * 0.54;
                float3 mask = tex2D(_MainTex, input.uv).rgb;
                float4 sides = UnpackNeighbors(mask.g);
                float4 corners = UnpackNeighbors(mask.b);
                float2 cellOffset = frac(grid) - 0.5;
                float3 result;
                float alpha;

                if (mask.r < 0.5)
                {
                    result = float3(0.244, 0.205, 0.325);
                    alpha = ContactShadow(cellOffset, sides, corners);
                }
                else
                {
                    float2 quadrant = step(0.0, cellOffset);
                    float2 facingSide = float2(lerp(sides.x, sides.y, quadrant.x),
                                               lerp(sides.z, sides.w, quadrant.y));
                    float facingCorner = lerp(lerp(corners.x, corners.y, quadrant.x),
                                              lerp(corners.z, corners.w, quadrant.x), quadrant.y);
                    // Shared sides have no curb. A missing diagonal with two shared sides
                    // still forms a concave corner in the visible curb.
                    float radius = 0.083 * (1.0 - facingSide.x) * (1.0 - facingSide.y);
                    float2 q = abs(cellOffset) - 0.5 - facingSide + radius;
                    float2 rounded = max(q, 0.0);
                    float outline = length(rounded) + min(max(q.x, q.y), 0.0) - radius;
                    float2 normal = q.x > q.y ? float2(1, 0) : float2(0, 1);
                    normal = dot(rounded, rounded) > 0.00001 ? normalize(rounded + 0.00001) : normal;
                    float capDistance = -outline;
                    float2 toCorner = 0.5 - abs(cellOffset);
                    float cornerDistance = length(toCorner);
                    if (facingSide.x * facingSide.y * (1.0 - facingCorner) > 0.5 && cornerDistance < capDistance)
                    {
                        capDistance = cornerDistance;
                        normal = normalize(toCorner + 0.00001);
                    }
                    normal *= lerp(-1.0, 1.0, quadrant);

                    float lit = dot(normal, normalize(float2(-0.53, 0.85)));
                    float curbstoneLength = 0.47;
                    float alongEdge = abs(normal.x) > abs(normal.y) ? grid.y + 0.16 : grid.x;
                    float seam = abs(frac(alongEdge / curbstoneLength + 0.5) - 0.5) * curbstoneLength;
                    float joint = 1.0 - smoothstep(0.004, 0.009 + aa, seam);

                    float3 body = lerp(float3(0.713, 0.535, 0.475), float3(0.914, 0.725, 0.617), saturate(0.54 + lit * 0.42));
                    float3 cap = float3(0.969, 0.855, 0.737) + lit * float3(0.034, 0.044, 0.047);
                    cap -= joint * float3(0.12, 0.16, 0.16) * smoothstep(0.013, 0.045, capDistance);
                    float3 curb = lerp(body, cap, smoothstep(0.010, 0.037, capDistance + lit * 0.011));
                    curb += 0.062 * saturate(1.0 - abs(capDistance - 0.037) / 0.014) * saturate(0.6 + lit * 0.4);
                    curb *= lerp(0.89, 1.0, smoothstep(0.101, 0.121, capDistance));
                    float3 stones = Cobblestones(grid, aa);
                    stones *= lerp(0.87, 1.0, smoothstep(0.12, 0.167, capDistance));
                    result = lerp(curb, stones, smoothstep(0.122 - aa, 0.122 + aa, capDistance));
                    alpha = 1.0 - smoothstep(-aa, max(aa * 0.25, 0.0001), outline);
                }

                #ifndef UNITY_COLORSPACE_GAMMA
                result = GammaToLinearSpace(saturate(result));
                #endif
                return float4(result, alpha);
            }
            ENDCG
        }
    }
}
