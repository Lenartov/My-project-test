#ifndef STYLIZED_ISLAND_WATER_COMMON_INCLUDED
#define STYLIZED_ISLAND_WATER_COMMON_INCLUDED

float WaterHash(float2 samplePosition)
{
    float3 value = frac(float3(samplePosition.xyx) * 0.1031);
    value += dot(value, value.yzx + 33.33);
    return frac((value.x + value.y) * value.z);
}

float WaterNoise(float2 samplePosition)
{
    float2 cell = floor(samplePosition);
    float2 weight = frac(samplePosition);
    weight = weight * weight * (3.0 - 2.0 * weight);
    return lerp(lerp(WaterHash(cell), WaterHash(cell + float2(1, 0)), weight.x),
        lerp(WaterHash(cell + float2(0, 1)), WaterHash(cell + 1.0), weight.x), weight.y);
}

float WaterFractal(float2 samplePosition)
{
    float value = WaterNoise(samplePosition) * 0.57;
    samplePosition = mul(float2x2(0.8, -0.6, 0.6, 0.8), samplePosition) * 2.07 + 13.7;
    value += WaterNoise(samplePosition) * 0.28;
    samplePosition = mul(float2x2(0.8, -0.6, 0.6, 0.8), samplePosition) * 2.13 + 7.3;
    return value + WaterNoise(samplePosition) * 0.15;
}

float2 WaterWarp(float2 coordinates, float motionTime)
{
    float2 distortion = float2(WaterFractal(coordinates * 0.31 + float2(motionTime * 0.13, 4.2)),
        WaterFractal(coordinates * 0.27 + float2(19.3, -motionTime * 0.11)));
    return coordinates + (distortion - 0.5) * (3.5 * _PatternChaos);
}

float WaterFlow(float2 coordinates, float motionTime)
{
    float2 warped = WaterWarp(coordinates, motionTime);
    float2 flowing = warped + float2(-motionTime * 0.19, motionTime * 0.12);
    float first = WaterNoise(flowing) * 0.75 + WaterNoise(flowing * 2.07 + 13.7) * 0.25;
    float2 rotated = mul(float2x2(0.8, -0.6, 0.6, 0.8), warped);
    float second = WaterNoise(rotated * 1.47 + float2(motionTime * 0.14, -motionTime * 0.23) + 27.4);
    return first * 0.7 + second * 0.3;
}

void AddWaterWave(float2 coordinates, float2 direction, float frequency, float weight, float speed,
    inout float height, inout float2 gradient)
{
    float phase = dot(coordinates, direction) * frequency + _Time.y * _WaveSpeed * speed;
    float amplitude = _WaveHeight * weight;
    height += sin(phase) * amplitude;
    gradient += direction * (cos(phase) * frequency * amplitude);
}

void WaterWaves(float2 coordinates, out float height, out float3 normal)
{
    height = 0.0;
    float2 gradient = 0.0;
    AddWaterWave(coordinates, float2(0.8, 0.6), 0.75, 0.55, 0.8, height, gradient);
    AddWaterWave(coordinates, float2(-0.6, 0.8), 1.15, 0.30, 1.1, height, gradient);
    AddWaterWave(coordinates, float2(0.96, -0.28), 1.65, 0.15, 0.6, height, gradient);
    normal = normalize(float3(-gradient.x, 1.0, -gradient.y));
}

#endif
