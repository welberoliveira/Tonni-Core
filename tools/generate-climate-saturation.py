"""Generate ClimateSaturation.csv from the CoolProp 8.1.0 HEOS tables."""

import argparse
import csv
import math
from pathlib import Path

import CoolProp
from CoolProp.CoolProp import PropsSI


# Celsius bounds stay in the validated two-phase range for both curves.
FLUIDS = (
    ("R-134a", "R134a", -60, 80),
    ("R-404A", "R404A", -60, 65),
    ("R-22", "R22", -60, 80),
    ("R-410A", "R410A", -60, 65),
    ("R-407C", "R407C", -60, 70),
    ("R-32", "R32", -60, 75),
    ("R-290", "R290", -60, 80),
    ("R-600a", "R600a", -60, 80),
    ("R-448A", "R448A.mix", -50, 60),
    ("R-449A", "R449A.mix", -50, 60),
    ("R-507A", "R507A", -60, 65),
    ("R-744", "CO2", -54, 30),
)


def pressure(fluid, celsius, quality):
    return PropsSI("P", "T", celsius + 273.15, "Q", quality, "HEOS::" + fluid)


def generate(path):
    if CoolProp.__version__ != "8.1.0":
        raise RuntimeError("Use CoolProp 8.1.0 to reproduce the embedded table.")
    rows = []
    for code, fluid, first, last in FLUIDS:
        previous = None
        maximum_error = 0.0
        for celsius in range(first, last + 1):
            values = tuple(pressure(fluid, celsius, q) for q in (0, 1))
            if not all(math.isfinite(value) and value > 0 for value in values) or values[1] > values[0] * 1.0000001:
                raise ValueError(f"Invalid saturation ordering for {code} at {celsius} °C")
            if previous is not None:
                for quality, (lower, upper) in enumerate(zip(previous, values)):
                    if upper <= lower:
                        raise ValueError(f"Non-monotonic pressure for {code} at {celsius} °C")
                    actual = pressure(fluid, celsius - 0.5, quality)
                    inverse = (math.log(actual) - math.log(lower)) / (math.log(upper) - math.log(lower))
                    maximum_error = max(maximum_error, abs(inverse - 0.5))
            previous = values
            rows.append((code, celsius, *(f"{value:.3f}" for value in values)))
        if maximum_error > 0.05:
            raise ValueError(f"Interpolation error for {code} exceeds 0.05 °C: {maximum_error:.4f}")
        print(f"{code}: {first} to {last} °C, maximum midpoint error {maximum_error:.4f} °C")
    with path.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream, lineterminator="\n")
        writer.writerow(("Fluid", "Celsius", "BubblePa", "DewPa"))
        writer.writerows(rows)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    generate(parser.parse_args().output)
