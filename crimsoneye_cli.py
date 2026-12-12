import argparse
import terminal_crimson_eye
import terminal_crimson_eye_palette


def main() -> None:
    parser = argparse.ArgumentParser(
        prog="crimsoneye",
        description="Interactive Crimson ASCII Eye for Kitty terminal.",
    )
    parser.add_argument(
        "-c", "--color",
        action="store_true",
        help="Use live Kitty terminal palette colors",
    )
    args = parser.parse_args()

    if args.color:
        terminal_crimson_eye_palette.main()
    else:
        terminal_crimson_eye.main()


if __name__ == "__main__":
    main()
