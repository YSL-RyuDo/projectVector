            TEXTURE2D(_RangeSun);

            half RangeShade(float3 p)
            {
                float2 uv = (p.xz + float2(-.4195,.7267)*p.y) / 128 + .5;
                // Filter visibility, not height. Mixing deck and roof heights leaves jagged silhouettes.
                if(any(uv<.002)||any(uv>.998))return 0;
                float2 texel = uv*1024-.5;
                int2 cell = int2(floor(texel));
                float2 w = frac(texel);
                float4 depth = float4(
                    LOAD_TEXTURE2D(_RangeSun,cell).r,
                    LOAD_TEXTURE2D(_RangeSun,cell+int2(1,0)).r,
                    LOAD_TEXTURE2D(_RangeSun,cell+int2(0,1)).r,
                    LOAD_TEXTURE2D(_RangeSun,cell+int2(1,1)).r);
                half4 cover = smoothstep(.16,.38,depth*25.5-3-p.y);
                half2 rows = lerp(cover.xz,cover.yw,w.x);
                return lerp(rows.x,rows.y,w.y);
            }
